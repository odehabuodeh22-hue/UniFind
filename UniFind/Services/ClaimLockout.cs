using UniFind.Models.Entities;

namespace UniFind.Services;

public static class ClaimLockout
{
    public const int MaxAttempts = 3;
    public static readonly TimeSpan Duration = TimeSpan.FromMinutes(30);

    public static bool IsLocked(VerificationChallenge challenge, DateTime now) =>
        challenge.LockedUntil is { } until && until > now;

    public static int Remaining(VerificationChallenge challenge) =>
        Math.Max(0, MaxAttempts - challenge.FailedAttempts);

    public static void RegisterFailure(VerificationChallenge challenge, DateTime now)
    {
        challenge.FailedAttempts++;
        if (challenge.FailedAttempts >= MaxAttempts) challenge.LockedUntil = now.Add(Duration);
    }

    public static void Reset(VerificationChallenge challenge)
    {
        challenge.FailedAttempts = 0;
        challenge.LockedUntil = null;
    }

    public static bool ResetIfExpired(VerificationChallenge challenge, DateTime now)
    {
        if (challenge.LockedUntil is not { } until || until > now) return false;
        Reset(challenge);
        return true;
    }
}
