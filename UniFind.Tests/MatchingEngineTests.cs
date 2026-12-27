using UniFind.Models.Entities;
using UniFind.Models.Enums;
using UniFind.Services;
using Xunit;

namespace UniFind.Tests;

public class MatchingEngineTests
{
    private static ItemReport Report(ReportType type, string title, int categoryId, DateTime createdAt) => new()
    {
        Type = type,
        Title = title,
        CategoryId = categoryId,
        Category = new Category { Id = categoryId, NameAr = "إلكترونيات" },
        CampusLocation = new CampusLocation { NameAr = "المكتبة", Latitude = 32.1, Longitude = 36.1 },
        CreatedAt = createdAt
    };

    [Fact]
    public void SimilarReportsAtSameLocationProduceStrongMatch()
    {
        var now = new DateTime(2026, 12, 27, 12, 0, 0, DateTimeKind.Utc);
        var lost = Report(ReportType.Lost, "iPhone 14 Pro", 1, now);
        var found = Report(ReportType.Found, "iPhone 14 Pro", 1, now.AddHours(1));

        var result = MatchingEngine.Evaluate(lost, found);

        Assert.NotNull(result);
        Assert.True(result.Score >= 90);
    }

    [Fact]
    public void DifferentCategoriesCannotMatch()
    {
        var now = DateTime.UtcNow;
        var lost = Report(ReportType.Lost, "هاتف", 1, now);
        var found = Report(ReportType.Found, "هاتف", 2, now);

        Assert.Null(MatchingEngine.Evaluate(lost, found));
    }

    [Fact]
    public void ReportsOfSameTypeCannotMatch()
    {
        var now = DateTime.UtcNow;
        var first = Report(ReportType.Lost, "هاتف", 1, now);
        var second = Report(ReportType.Lost, "هاتف", 1, now);

        Assert.Null(MatchingEngine.Evaluate(first, second));
    }
}
