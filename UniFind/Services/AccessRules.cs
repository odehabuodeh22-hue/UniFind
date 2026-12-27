using UniFind.Models.Entities;
using UniFind.Models.Enums;

namespace UniFind.Services;

public static class AccessRules
{
    public static IQueryable<MatchSuggestion> ClaimableBy(this IQueryable<MatchSuggestion> matches, int userId) =>
        matches.Where(m => m.LostReport.ReporterId == userId && !m.IsDismissed
                           && m.FoundReport.Status != ReportStatus.Hidden
                           && m.FoundReport.Status != ReportStatus.Returned);

    public static IQueryable<ChatThread> AccessibleTo(this IQueryable<ChatThread> threads, int userId) =>
        threads.Where(t => t.IsUnlocked && (t.OwnerId == userId || t.FinderId == userId));

    public static IQueryable<ItemReport> ManageableBy(this IQueryable<ItemReport> reports, int userId, bool isAdmin) =>
        reports.Where(r => isAdmin || r.ReporterId == userId);
}
