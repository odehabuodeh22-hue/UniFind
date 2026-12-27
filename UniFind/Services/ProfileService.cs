using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using UniFind.Data;
using UniFind.Models;
using UniFind.Models.Entities;
using UniFind.Models.Enums;
using UniFind.ViewModels;

namespace UniFind.Services;

public sealed class ProfileService
{
    private readonly ApplicationDbContext _db;
    private readonly ImageStorage _images;
    private readonly UploadStoragePaths _uploads;
    
    public ProfileService(ApplicationDbContext db, ImageStorage images, UploadStoragePaths uploads)
    { _db = db; _images = images; _uploads = uploads; }

    public async Task<UserSignProfileViewModel> GetAsync(int uid)
    {
        var user = await _db.Users.AsNoTracking().FirstAsync(u => u.Id == uid);

        var reports = await _db.ItemReports.AsNoTracking()
            .Active().Where(r => r.ReporterId == uid)
            .OrderByDescending(r => r.CreatedAt)
            .Select(r => new MyReportTimelineVm
            {
                ReportId = r.Id,
                Title = r.Title,
                ReferenceCode = r.ReferenceCode,
                IsLost = r.Type == ReportType.Lost,
                Stage = r.Status == ReportStatus.Verified ? 3 : r.Status == ReportStatus.Matched ? 2 : 1,
                MatchId = _db.MatchSuggestions
                    .Where(m => !m.IsDismissed && (m.LostReportId == r.Id || m.FoundReportId == r.Id))
                    .OrderByDescending(m => m.Score).Select(m => (int?)m.Id).FirstOrDefault(),
                MatchScore = _db.MatchSuggestions
                    .Where(m => !m.IsDismissed && (m.LostReportId == r.Id || m.FoundReportId == r.Id))
                    .OrderByDescending(m => m.Score).Select(m => (int?)m.Score).FirstOrDefault(),
                ThreadId = _db.ChatThreads
                    .Where(t => t.MatchSuggestion.LostReportId == r.Id || t.MatchSuggestion.FoundReportId == r.Id)
                    .Select(t => (Guid?)t.Id).FirstOrDefault()
            }).ToListAsync();

        return new UserSignProfileViewModel
        {
            FullName = user.FullName, CollegeName = user.CollegeName,
            UniversityEmail = user.UniversityEmail, ImagePath = user.ImagePath,
            ActiveReports = reports
        };
    }

    public async Task<byte[]> ExportAsync(int uid)
    {
        var user = await _db.Users.AsNoTracking().FirstAsync(u => u.Id == uid);
        var reports = await _db.ItemReports.AsNoTracking().Where(r => r.ReporterId == uid)
            .Select(r => new { r.ReferenceCode, Type = r.Type.ToString(), Status = r.Status.ToString(), r.Title, r.CreatedAt }).ToListAsync();
        var messages = await _db.ChatMessages.AsNoTracking().Where(m => m.SenderId == uid)
            .Select(m => new { m.Body, m.SentAt }).ToListAsync();

        var json = JsonSerializer.SerializeToUtf8Bytes(
            new { user.FullName, user.CollegeName, user.UniversityEmail, user.CreatedAt, reports, messages },
            new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        return json;
    }

    public async Task DeleteAsync(int uid)
    {
        var user = await _db.Users.FirstAsync(u => u.Id == uid);
        var imagePaths = await _db.ItemReports.Where(r => r.ReporterId == uid).Select(r => r.ImagePath).ToListAsync();
        var reportIds = await _db.ItemReports.Where(r => r.ReporterId == uid).Select(r => r.Id).ToListAsync();

        await using var tx = await _db.Database.BeginTransactionAsync();
        await ReportCleanup.RemoveReportsAsync(_db, reportIds, uid);
        _db.Users.Remove(user);
        await _db.SaveChangesAsync();
        await tx.CommitAsync();

        imagePaths.ForEach(p => _images.Delete(p, _uploads.Root));
        _images.Delete(user.ImagePath, _uploads.Root);
    }
}
