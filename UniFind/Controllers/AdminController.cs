using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using UniFind.Models.Entities;
using UniFind.Models.Enums;
using UniFind.Data;
using UniFind.Services;
using UniFind.ViewModels;
using UniFind.Models;

namespace UniFind.Controllers;

[Authorize(Roles = AppRoles.Admin)]
public class AdminController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly AdminDashboardService _dashboard;

    private readonly ImageStorage _images;
    private readonly UploadStoragePaths _uploads;

    public AdminController(ApplicationDbContext db, AdminDashboardService dashboard,
                           ImageStorage images, UploadStoragePaths uploads)
    {
        _db = db; _dashboard = dashboard; _images = images; _uploads = uploads;
    }

    public async Task<IActionResult> Index() => View(await _dashboard.BuildAsync(User.GetUserId()));

    [HttpPost]
    public async Task<IActionResult> Resolve(int id, string decision)
    {
        var report = await _db.ItemReports.FirstOrDefaultAsync(r => r.Id == id);
        if (report is null) return NotFound();

        string action;
        string? imageToDelete = null;
        switch (decision)
        {
            case "remove":
                report.Status = ReportStatus.Hidden; report.FlagReason = null; action = "Moderation.Remove"; break;
            case "hideimage":
                imageToDelete = report.ImagePath;
                report.ImagePath = null; report.FlagReason = null; action = "Moderation.HideImage"; break;
            case "dismiss":
                report.FlagReason = null; action = "Moderation.Dismiss"; break;
            default:
                return BadRequest();
        }

        _db.AuditLogs.Add(new AuditLog
        {
            AdminUserId = User.GetUserId(),
            Action = action,
            TargetEntity = nameof(ItemReport),
            TargetId = report.Id.ToString(),
            Details = $"{report.ReferenceCode} — {report.Title}"
        });
        await using var tx = await _db.Database.BeginTransactionAsync();
        await _db.SaveChangesAsync();
        if (report.Status == ReportStatus.Hidden) await ReleaseCounterpartsAsync(report.Id);
        await tx.CommitAsync();

        // إخفاء الصورة يحذف الملف أيضاً، وإلا يبقى متاحاً لمن يعرف رابطه
        _images.Delete(imageToDelete, _uploads.Root);

        TempData["Success"] = "تم تنفيذ الإجراء وتسجيله في سجل التدقيق.";
        return RedirectToAction(nameof(Index));
    }

    private async Task ReleaseCounterpartsAsync(int hiddenId)
    {
        var threads = await _db.ChatThreads
            .Where(t => t.ClosedAt == null
                        && (t.MatchSuggestion.LostReportId == hiddenId || t.MatchSuggestion.FoundReportId == hiddenId))
            .ToListAsync();
        threads.ForEach(t => t.ClosedAt = DateTime.UtcNow);
        await _db.SaveChangesAsync();

        var matches = await _db.MatchSuggestions.AsNoTracking()
            .Where(m => m.LostReportId == hiddenId || m.FoundReportId == hiddenId)
            .Select(m => new { m.LostReportId, m.FoundReportId }).ToListAsync();
        var counterparts = matches.Select(m => m.LostReportId == hiddenId ? m.FoundReportId : m.LostReportId).ToList();
        await ReportCleanup.RefreshStatusesAsync(_db, counterparts);
    }
}
