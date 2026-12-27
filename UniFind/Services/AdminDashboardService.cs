using Microsoft.EntityFrameworkCore;
using UniFind.Data;
using UniFind.Models;
using UniFind.Models.Entities;
using UniFind.Models.Enums;
using UniFind.ViewModels;

namespace UniFind.Services;

public sealed class AdminDashboardService
{
    private readonly ApplicationDbContext _db;

    public AdminDashboardService(ApplicationDbContext db) => _db = db;

    public async Task<AdminDashboardViewModel> BuildAsync(int uid)
    {
        var admin = await _db.Users.AsNoTracking().FirstAsync(u => u.Id == uid);

        var visible = _db.ItemReports.AsNoTracking().NotHidden();
        var flagged = visible.Where(r => r.FlagReason != null);

        return new AdminDashboardViewModel
        {
            AdminName = admin.FullName,
            AdminCollege = admin.CollegeName,
            Metrics = await BuildMetricsAsync(visible, flagged),
            Hotspots = await BuildHotspotsAsync(visible),
            Categories = await _db.Categories.AsNoTracking().Where(c => c.IsActive).OrderBy(c => c.DisplayOrder)
                .Select(c => new CategoryStatsVm
                {
                    Id = c.Id, Name = c.NameAr,
                    Count = _db.ItemReports.Count(r => r.CategoryId == c.Id && r.Status != ReportStatus.Hidden)
                }).ToListAsync(),
            FlaggedReports = await flagged.OrderByDescending(r => r.CreatedAt).Take(20)
                .Select(r => new ModerationQueueItemVm
                {
                    Id = r.Id, ReferenceCode = r.ReferenceCode, Title = r.Title,
                    Reason = r.FlagReason!, HasImage = r.ImagePath != null
                }).ToListAsync(),
            RecentAudit = await _db.AuditLogs.AsNoTracking().OrderByDescending(a => a.Timestamp).Take(8)
                .Select(a => new AuditLogVm
                {
                    Timestamp = a.Timestamp, AdminName = a.AdminUser.FullName,
                    Action = a.Action, Target = a.TargetEntity + " #" + a.TargetId
                }).ToListAsync()
        };
    }

    private static async Task<AdminKpiVm> BuildMetricsAsync(IQueryable<ItemReport> visible, IQueryable<ItemReport> flagged)
    {
        var weekAgo = DateTime.UtcNow.AddDays(-7);
        var total = await visible.CountAsync();
        var returned = await visible.CountAsync(r => r.Status == ReportStatus.Returned);

        var returnedTimes = await visible
            .Where(r => r.Status == ReportStatus.Returned && r.ReturnedAt != null)
            .Select(r => new { r.CreatedAt, r.ReturnedAt }).ToListAsync();
        var avgHours = returnedTimes.Count == 0 ? 0 : returnedTimes.Average(r => (r.ReturnedAt!.Value - r.CreatedAt).TotalHours);

        return new AdminKpiVm
        {
            TotalReports = total,
            NewThisWeek = await visible.CountAsync(r => r.CreatedAt >= weekAgo),
            ReturnedCount = returned,
            ReturnRatePercent = total == 0 ? 0 : (int)Math.Round(returned * 100.0 / total),
            AvgReturnHours = Math.Round(avgHours, 1),
            PendingReview = await flagged.CountAsync()
        };
    }

    private static async Task<List<CampusHotspotVm>> BuildHotspotsAsync(IQueryable<ItemReport> visible)
    {
        var monthAgo = DateTime.UtcNow.AddDays(-30);
        var byLocation = await visible.Where(r => r.CreatedAt >= monthAgo)
            .GroupBy(r => r.CampusLocation.NameAr)
            .Select(g => new { Name = g.Key, Count = g.Count() })
            .OrderByDescending(x => x.Count).Take(4).ToListAsync();
        var monthTotal = byLocation.Sum(x => x.Count);

        return byLocation.Select(x => new CampusHotspotVm
        {
            Name = x.Name,
            Percent = monthTotal == 0 ? 0 : (int)Math.Round(x.Count * 100.0 / monthTotal)
        }).ToList();
    }
}
