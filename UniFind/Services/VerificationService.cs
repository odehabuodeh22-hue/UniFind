using System.Data;
using Microsoft.EntityFrameworkCore;
using UniFind.Data;
using UniFind.Models;
using UniFind.Models.Entities;
using UniFind.Models.Enums;
using UniFind.ViewModels;

namespace UniFind.Services;

public enum ClaimOutcome { NotFound, Locked, WrongAnswer, Unavailable, Opened, Unlocked }
public sealed record ClaimResult(ClaimOutcome Outcome, Guid? ThreadId = null);

/// <summary>التحقق السري وفتح المحادثة داخل معاملة واحدة.</summary>
public sealed class VerificationService
{
    private readonly ApplicationDbContext _db;
    private readonly ISecretHasher _hasher;

    public VerificationService(ApplicationDbContext db, ISecretHasher hasher) { _db = db; _hasher = hasher; }

    public Task<MatchSuggestion?> LoadAsync(int id, int uid)
    {
        return _db.MatchSuggestions
            .Include(x => x.LostReport).ThenInclude(r => r.CampusLocation)
            .Include(x => x.FoundReport).ThenInclude(r => r.CampusLocation)
            .Include(x => x.FoundReport).ThenInclude(r => r.VerificationChallenge)
            .ClaimableBy(uid)
            .FirstOrDefaultAsync(x => x.Id == id);
    }

    public async Task ResetLockIfExpiredAsync(VerificationChallenge? c)
    {
        if (c is not null && ClaimLockout.ResetIfExpired(c, DateTime.UtcNow))
            await _db.SaveChangesAsync();
    }

   
    public async Task<ClaimResult> ClaimAsync(MatchSuggestion m, string answer)
    {
        var challenge = m.FoundReport.VerificationChallenge;
        if (challenge is null) return new(ClaimOutcome.NotFound);

        // Serialize verification attempts for this challenge. UPDLOCK prevents two
        // simultaneous requests from both consuming the same remaining attempt.
        await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var lockedChallenge = await _db.VerificationChallenges
          .FromSql($"SELECT * FROM [VerificationChallenges] WITH (UPDLOCK, ROWLOCK) WHERE [Id] = {challenge.Id}")
            .AsTracking().FirstOrDefaultAsync();
        if (lockedChallenge is null) return new(ClaimOutcome.NotFound);
        await _db.Entry(challenge).ReloadAsync();
        challenge = lockedChallenge;

        var now = DateTime.UtcNow;
        if (ClaimLockout.ResetIfExpired(challenge, now))
            await _db.SaveChangesAsync();

        if (ClaimLockout.IsLocked(challenge, now))
        {
            await tx.RollbackAsync();
            return new(ClaimOutcome.Locked);
        }

        var ok = _hasher.Verify(AnswerNormalizer.Normalize(answer), challenge.AnswerHash);
        if (!ok)
        {
            ClaimLockout.RegisterFailure(challenge, now);
            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            return new(ClaimOutcome.WrongAnswer);
        }

        // Lock the found report itself, not merely the match row. A found report can
        // have several suggestions; only the first successful claimant may proceed.
        var currentStatus = await _db.Database.SqlQuery<int>(
            $"SELECT CAST([Status] AS int) AS [Value] FROM [ItemReports] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {m.FoundReport.Id}")
            .SingleAsync();
        if (currentStatus == (int)ReportStatus.Verified || currentStatus == (int)ReportStatus.Returned || currentStatus == (int)ReportStatus.Hidden)
        {
            await tx.RollbackAsync();
            return new(ClaimOutcome.Unavailable);
        }

        var alreadyOpened = await _db.ChatThreads.AnyAsync(t => t.MatchSuggestionId == m.Id);
        if (alreadyOpened)
        {
            await tx.RollbackAsync();
            var existingId = await _db.ChatThreads.Where(t => t.MatchSuggestionId == m.Id)
                .Select(t => t.Id).FirstAsync();
            return new(ClaimOutcome.Opened, existingId);
        }

        ClaimLockout.Reset(challenge);
        var thread = new ChatThread
        {
            MatchSuggestionId = m.Id,
            OwnerId = m.LostReport.ReporterId,
            FinderId = m.FoundReport.ReporterId,
            IsUnlocked = true
        };
        m.LostReport.Status = ReportStatus.Verified;
        m.FoundReport.Status = ReportStatus.Verified;
        _db.ChatThreads.Add(thread);
        await _db.SaveChangesAsync();
        await tx.CommitAsync();

        return new(ClaimOutcome.Unlocked, thread.Id);
    }
}
