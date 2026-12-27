using System.Text.RegularExpressions;
using UniFind.Models.Entities;
using UniFind.Models.Enums;

namespace UniFind.Services;

public sealed record MatchResult(int Score, IReadOnlyList<string> Reasons);

public static class MatchingEngine
{
    public const int Threshold = 45;

    public static MatchResult? Evaluate(ItemReport lost, ItemReport found)
    {
        if (lost.Type != ReportType.Lost || found.Type != ReportType.Found) return null;
        if (lost.CategoryId != found.CategoryId) return null;

        var reasons = new List<string> { $"نفس الفئة: {lost.Category.NameAr}" };
        double score = 30;

        var sim = TitleSimilarity(lost.Title, found.Title);
        score += 30 * sim;
        if (sim > 0) reasons.Add("تشابه في وصف الغرض");

        var meters = DistanceMeters(lost.CampusLocation, found.CampusLocation);
        score += 25 * (1 - Math.Min(meters, 1000) / 1000.0);
        reasons.Add(meters < 1 ? "نفس الموقع" : $"مسافة {Math.Round(meters)} م");

        var hours = Math.Abs((found.CreatedAt - lost.CreatedAt).TotalHours);
        score += 15 * (1 - Math.Min(hours, 72) / 72.0);
        reasons.Add($"فارق {Math.Round(hours)} ساعات");

        var final = (int)Math.Round(Math.Min(score, 100));
        return final >= Threshold ? new MatchResult(final, reasons) : null;
    }

    private static double TitleSimilarity(string a, string b)
    {
        var ta = Tokens(a); var tb = Tokens(b);
        if (ta.Count == 0 || tb.Count == 0) return 0;
        var inter = ta.Intersect(tb).Count();
        var union = ta.Union(tb).Count();
        return (double)inter / union;
    }

    private static HashSet<string> Tokens(string s) =>
        Regex.Split(AnswerNormalizer.Normalize(s), @"[^\p{L}\p{N}]+")
             .Where(t => t.Length >= 2).ToHashSet();

    private static double DistanceMeters(CampusLocation a, CampusLocation b)
    {
        const double R = 6371000;
        double ToRad(double d) => d * Math.PI / 180;
        var dLat = ToRad(b.Latitude - a.Latitude);
        var dLon = ToRad(b.Longitude - a.Longitude);
        var h = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(ToRad(a.Latitude)) * Math.Cos(ToRad(b.Latitude)) *
                Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * R * Math.Asin(Math.Sqrt(h));
    }
}
