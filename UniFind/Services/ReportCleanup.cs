using Microsoft.EntityFrameworkCore;
using UniFind.Data;
using UniFind.Models.Enums;

namespace UniFind.Services;

public static class ReportCleanup
{
    public static async Task RemoveReportsAsync(ApplicationDbContext db, IReadOnlyCollection<int> reportIds, int? alsoUserId = null)
    {
        var matches = await db.MatchSuggestions.AsNoTracking()
            .Where(m => reportIds.Contains(m.LostReportId) || reportIds.Contains(m.FoundReportId))
            .Select(m => new { m.Id, m.LostReportId, m.FoundReportId }).ToListAsync();
        var matchIds = matches.Select(m => m.Id).ToList();
        var counterpartIds = matches.SelectMany(m => new[] { m.LostReportId, m.FoundReportId })
            .Except(reportIds).ToList();

        var threadIds = await db.ChatThreads
            .Where(t => matchIds.Contains(t.MatchSuggestionId)
                        || (alsoUserId != null && (t.OwnerId == alsoUserId || t.FinderId == alsoUserId)))
            .Select(t => t.Id).ToListAsync();

        db.ChatMessages.RemoveRange(db.ChatMessages.Where(m => threadIds.Contains(m.ThreadId)
                                    || (alsoUserId != null && m.SenderId == alsoUserId)));
        db.ChatThreads.RemoveRange(db.ChatThreads.Where(t => threadIds.Contains(t.Id)));
        db.MatchSuggestions.RemoveRange(db.MatchSuggestions.Where(m => matchIds.Contains(m.Id)));
        db.VerificationChallenges.RemoveRange(db.VerificationChallenges.Where(c => reportIds.Contains(c.ItemReportId)));
        db.ItemReports.RemoveRange(db.ItemReports.Where(r => reportIds.Contains(r.Id)));
        await db.SaveChangesAsync();

        await RefreshStatusesAsync(db, counterpartIds);
    }

    /// <summary>
    /// يعيد حساب حالة البلاغات بعد حذف أو إخفاء الطرف المقابل، حتى لا يبقى بلاغ
    /// عالقاً بحالة "مطابق" أو "تم التحقق" فيخرج من رادار المطابقة.
    /// </summary>
    public static async Task RefreshStatusesAsync(ApplicationDbContext db, IReadOnlyCollection<int> reportIds)
    {
        if (reportIds.Count == 0) return;

        var reports = await db.ItemReports
            .Where(r => reportIds.Contains(r.Id)
                        && (r.Status == ReportStatus.Matched || r.Status == ReportStatus.Verified))
            .ToListAsync();

        foreach (var report in reports)
        {
            var hasOpenThread = await db.ChatThreads.AnyAsync(t => t.ClosedAt == null
                && (t.MatchSuggestion.LostReportId == report.Id || t.MatchSuggestion.FoundReportId == report.Id)
                && t.MatchSuggestion.LostReport.Status != ReportStatus.Hidden
                && t.MatchSuggestion.FoundReport.Status != ReportStatus.Hidden);

            var hasLiveMatch = await db.MatchSuggestions.AnyAsync(m => !m.IsDismissed
                && (m.LostReportId == report.Id || m.FoundReportId == report.Id)
                && m.LostReport.Status != ReportStatus.Hidden && m.LostReport.Status != ReportStatus.Returned
                && m.FoundReport.Status != ReportStatus.Hidden && m.FoundReport.Status != ReportStatus.Returned);

            report.Status = hasOpenThread ? ReportStatus.Verified
                : hasLiveMatch ? ReportStatus.Matched
                : ReportStatus.Active;
        }

        await db.SaveChangesAsync();
    }
}
