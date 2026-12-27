using UniFind.Models.Entities;

namespace UniFind.Services;

public static class AccountLockout
{
    public const int MaxFailures = 5;
    public static readonly TimeSpan Duration = TimeSpan.FromMinutes(15);

    public static bool IsLocked(User user, DateTime now) => user.LockoutEnd is { } end && end > now;

    public static void RegisterFailure(User user, DateTime now)
    {
        user.FailedLoginCount++;
        if (user.FailedLoginCount < MaxFailures) return;
        user.LockoutEnd = now.Add(Duration);
        user.FailedLoginCount = 0;
    }

    public static void Reset(User user)
    {
        user.FailedLoginCount = 0;
        user.LockoutEnd = null;
    }
}
