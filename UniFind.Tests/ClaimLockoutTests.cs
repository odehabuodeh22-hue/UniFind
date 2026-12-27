using Xunit;
using UniFind.Models.Entities;
using UniFind.Services;

namespace UniFind.Tests;

public class ClaimLockoutTests
{
    [Fact]
    public void ThirdFailureLocksChallengeForThirtyMinutes()
    {
        var challenge = new VerificationChallenge();
        var now = new DateTime(2026, 12, 27, 12, 0, 0, DateTimeKind.Utc);

        ClaimLockout.RegisterFailure(challenge, now);
        ClaimLockout.RegisterFailure(challenge, now);
        Assert.False(ClaimLockout.IsLocked(challenge, now));

        ClaimLockout.RegisterFailure(challenge, now);

        Assert.True(ClaimLockout.IsLocked(challenge, now));
        Assert.Equal(now.AddMinutes(30), challenge.LockedUntil);
        Assert.Equal(0, ClaimLockout.Remaining(challenge));
    }

    [Fact]
    public void ExpiredLockResetsAttempts()
    {
        var challenge = new VerificationChallenge
        {
            FailedAttempts = 3,
            LockedUntil = new DateTime(2026, 12, 27, 12, 0, 0, DateTimeKind.Utc)
        };

        var changed = ClaimLockout.ResetIfExpired(challenge, new DateTime(2026, 12, 27, 12, 31, 0, DateTimeKind.Utc));

        Assert.True(changed);
        Assert.Equal(0, challenge.FailedAttempts);
        Assert.Null(challenge.LockedUntil);
    }
}
