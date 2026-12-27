using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using UniFind.Models.Entities;
using UniFind.Models.Enums;
using UniFind.Services;
using UniFind.Data;

namespace UniFind.Services;

public class MatchSuggestionService(ApplicationDbContext db)
{
    private static readonly JsonSerializerOptions Json = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static List<string> ParseReasons(string json) =>
        JsonSerializer.Deserialize<List<string>>(json, Json) ?? new();

    public async Task<MatchSuggestion?> GenerateAsync(int reportId)
    {
        var report = await db.ItemReports
            .Include(r => r.Category).Include(r => r.CampusLocation)
            .FirstAsync(r => r.Id == reportId);

        var opposite = report.Type == ReportType.Lost ? ReportType.Found : ReportType.Lost;

        var candidates = await db.ItemReports
            .Include(r => r.Category).Include(r => r.CampusLocation)
            .Where(r => r.Type == opposite
                        && r.CategoryId == report.CategoryId
                        && r.ReporterId != report.ReporterId
                        && (r.Status == ReportStatus.Active || r.Status == ReportStatus.Matched))
            .ToListAsync();

        // All candidates share the newly-created report, so load existing pairs once
        // instead of issuing one database query per candidate (N+1 query pattern).
        var existingPairs = await db.MatchSuggestions.AsNoTracking()
            .Where(m => m.LostReportId == reportId || m.FoundReportId == reportId)
            .Select(m => new { m.LostReportId, m.FoundReportId })
            .ToListAsync();
        var existing = existingPairs.Select(m => (m.LostReportId, m.FoundReportId)).ToHashSet();

        MatchSuggestion? best = null;
        foreach (var c in candidates)
        {
            var lost = report.Type == ReportType.Lost ? report : c;
            var found = report.Type == ReportType.Found ? report : c;

            var result = MatchingEngine.Evaluate(lost, found);
            if (result is null) continue;

            if (existing.Contains((lost.Id, found.Id))) continue;

            var suggestion = new MatchSuggestion
            {
                LostReportId = lost.Id,
                FoundReportId = found.Id,
                Score = result.Score,
                ReasonsJson = JsonSerializer.Serialize(result.Reasons, Json)
            };
            db.MatchSuggestions.Add(suggestion);

            if (lost.Status == ReportStatus.Active) lost.Status = ReportStatus.Matched;
            if (found.Status == ReportStatus.Active) found.Status = ReportStatus.Matched;

            if (best is null || suggestion.Score > best.Score) best = suggestion;
        }

        await db.SaveChangesAsync();
        return best;
    }
}
