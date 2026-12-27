using UniFind.Models.Entities;
using UniFind.Services;
using Xunit;

namespace UniFind.Tests;

public class AccessRulesTests
{
    [Fact]
    public void OnlyParticipantsOfAnUnlockedThreadCanReadIt()
    {
        var threads = new[]
        {
            new ChatThread { OwnerId = 1, FinderId = 2, IsUnlocked = true },
            new ChatThread { OwnerId = 1, FinderId = 2, IsUnlocked = false }
        }.AsQueryable();

        Assert.Single(threads.AccessibleTo(1));
        Assert.Single(threads.AccessibleTo(2));
        Assert.Empty(threads.AccessibleTo(3));
    }

    [Fact]
    public void OnlyTheReporterOrAnAdminCanManageAReport()
    {
        var reports = new[] { new ItemReport { ReporterId = 1 } }.AsQueryable();

        Assert.Single(reports.ManageableBy(1, false));
        Assert.Empty(reports.ManageableBy(2, false));
        Assert.Single(reports.ManageableBy(2, true));
    }
}
