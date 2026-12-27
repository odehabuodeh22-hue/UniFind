using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using UniFind.Data;
using UniFind.Services;
using Xunit;

namespace UniFind.Tests;

public sealed class CodeTicketsTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly ApplicationDbContext _db;
    private readonly CodeTickets _tickets;
    private readonly DateTime _now = new(2026, 12, 28, 10, 0, 0, DateTimeKind.Utc);

    public CodeTicketsTests()
    {
        _connection.Open();
        _db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();
        _tickets = new CodeTickets(_db);
    }

    public void Dispose() { _db.Dispose(); _connection.Dispose(); }

    private async Task<(Guid Id, string Code)> Issue() =>
        (await _tickets.IssueAsync("reset", "a@zu.edu.jo", "x", _now))!.Value;

    private static string Wrong(string code) => code == "000000" ? "111111" : "000000";

    [Fact]
    public async Task RightCodeWorksOnlyOnce()
    {
        var t = await Issue();
        Assert.NotNull(await _tickets.RedeemAsync(t.Id, "reset", t.Code, _now));
        Assert.Null(await _tickets.RedeemAsync(t.Id, "reset", t.Code, _now));
    }

    [Fact]
    public async Task FiveWrongAttemptsKillTheCode()
    {
        var t = await Issue();
        for (var i = 0; i < CodeTickets.MaxAttempts; i++)
            Assert.Null(await _tickets.RedeemAsync(t.Id, "reset", Wrong(t.Code), _now));
        Assert.Null(await _tickets.RedeemAsync(t.Id, "reset", t.Code, _now));
    }

    [Fact]
    public async Task ExpiredCodeOrWrongPurposeIsRejected()
    {
        var t = await Issue();
        Assert.Null(await _tickets.RedeemAsync(t.Id, "signup", t.Code, _now));
        Assert.Null(await _tickets.RedeemAsync(t.Id, "reset", t.Code, _now.AddMinutes(11)));
    }

    [Fact]
    public async Task SixthCodeInAnHourIsRefused()
    {
        for (var i = 0; i < CodeTickets.MaxPerHour; i++) await Issue();
        Assert.Null(await _tickets.IssueAsync("reset", "a@zu.edu.jo", "x", _now));
    }

    [Fact]
    public void SessionStampChangesWithThePassword() =>
        Assert.NotEqual(SessionStamp.Of("old-hash"), SessionStamp.Of("new-hash"));
}
