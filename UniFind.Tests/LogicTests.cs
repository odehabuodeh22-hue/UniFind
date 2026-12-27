using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using UniFind.Models;
using UniFind.Models.Entities;
using UniFind.Models.Enums;
using UniFind.Services;
using UniFind.ViewModels;
using Xunit;

namespace UniFind.Tests;

public class AccountLockoutTests
{
    private static readonly DateTime Now = new(2026, 12, 27, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void FifthFailureLocksForFifteenMinutes()
    {
        var user = new User();
        for (var i = 0; i < AccountLockout.MaxFailures - 1; i++) AccountLockout.RegisterFailure(user, Now);
        Assert.False(AccountLockout.IsLocked(user, Now));

        AccountLockout.RegisterFailure(user, Now);

        Assert.True(AccountLockout.IsLocked(user, Now));
        Assert.Equal(Now.AddMinutes(15), user.LockoutEnd);
        Assert.Equal(0, user.FailedLoginCount);
        Assert.False(AccountLockout.IsLocked(user, Now.AddMinutes(15)));
    }

    [Fact]
    public void ResetClearsCounterAndLock()
    {
        var user = new User { FailedLoginCount = 3, LockoutEnd = Now.AddHours(1) };
        AccountLockout.Reset(user);
        Assert.Equal(0, user.FailedLoginCount);
        Assert.Null(user.LockoutEnd);
    }
}

public class ClaimLockoutBoundaryTests
{
    private static readonly DateTime Now = new(2026, 12, 27, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void ActiveLockIsNotReset()
    {
        var c = new VerificationChallenge { FailedAttempts = 3, LockedUntil = Now.AddMinutes(1) };
        Assert.False(ClaimLockout.ResetIfExpired(c, Now));
        Assert.Equal(3, c.FailedAttempts);
    }

    [Fact]
    public void LockEndsExactlyAtItsExpiry()
    {
        var c = new VerificationChallenge { FailedAttempts = 3, LockedUntil = Now };
        Assert.False(ClaimLockout.IsLocked(c, Now));
        Assert.True(ClaimLockout.ResetIfExpired(c, Now));
    }

    [Fact]
    public void RemainingNeverGoesNegative() =>
        Assert.Equal(0, ClaimLockout.Remaining(new VerificationChallenge { FailedAttempts = 9 }));
}

public class TextNormalizationTests
{
    [Theory]
    [InlineData("إيمان", "ايمان")]
    [InlineData("آمال", "امال")]
    [InlineData("مستشفى", "مستشفي")]
    [InlineData("مـــرحبا", "مرحبا")]
    [InlineData("  BLUE \t Bag ", "blue bag")]
    [InlineData("   ", "")]
    public void NormalizeHandlesArabicVariantsAndSpacing(string input, string expected) =>
        Assert.Equal(expected, AnswerNormalizer.Normalize(input));
}

public class FormattingTests
{
    [Theory]
    [InlineData(0.5, "الآن")]
    [InlineData(5.5, "قبل 5 د")]
    [InlineData(65, "قبل ساعة")]
    [InlineData(125, "منذ ساعتين")]
    [InlineData(305, "قبل 5 ساعات")]
    [InlineData(1500, "أمس")]
    [InlineData(4380, "قبل 3 أيام")]
    public void TimeAgoDescribesElapsedTime(double minutesAgo, string expected) =>
        Assert.Equal(expected, ArabicFormat.TimeAgo(DateTime.UtcNow.AddMinutes(-minutesAgo)));

    [Fact]
    public void ToLocalUsesAmmanTime() =>
        Assert.Equal(15, ArabicFormat.ToLocal(new DateTime(2026, 1, 15, 12, 0, 0)).Hour);

    [Fact]
    public void EveryTypeAndStatusHasALabelAndBadge()
    {
        Assert.Equal("مفقود", Labels.Type(ReportType.Lost));
        Assert.Equal("موجود", Labels.Type(ReportType.Found));
        Assert.NotEqual(Labels.TypeBadge(ReportType.Lost), Labels.TypeBadge(ReportType.Found));
        var all = Enum.GetValues<ReportStatus>();
        Assert.Equal(all.Length, all.Select(Labels.Status).Distinct().Count());
        Assert.Equal(all.Length, all.Select(Labels.StatusBadge).Distinct().Count());
    }
}

public class MatchingEngineBoundaryTests
{
    private static readonly DateTime Now = new(2026, 12, 27, 12, 0, 0, DateTimeKind.Utc);

    private static ItemReport Report(ReportType type, string title, double lat = 32.1, double hours = 0) => new()
    {
        Type = type, Title = title, CategoryId = 1,
        Category = new Category { Id = 1, NameAr = "مفاتيح" },
        CampusLocation = new CampusLocation { Latitude = lat, Longitude = 36.1 },
        CreatedAt = Now.AddHours(hours)
    };

    [Fact]
    public void ScoreExactlyAtThresholdIsAccepted()
    {
        // category 30 + same time 15; no title overlap, location more than 1 km away
        var result = MatchingEngine.Evaluate(Report(ReportType.Lost, "alpha"), Report(ReportType.Found, "beta", lat: 33.1));
        Assert.NotNull(result);
        Assert.Equal(MatchingEngine.Threshold, result.Score);
    }

    [Fact]
    public void WeakCandidateBelowThresholdIsRejected() =>
        Assert.Null(MatchingEngine.Evaluate(
            Report(ReportType.Lost, "alpha"), Report(ReportType.Found, "beta", lat: 33.1, hours: 36)));

    [Fact]
    public void IdenticalReportsScoreOneHundredWithFourReasons()
    {
        var result = MatchingEngine.Evaluate(Report(ReportType.Lost, "blue keys"), Report(ReportType.Found, "blue keys"));
        Assert.NotNull(result);
        Assert.Equal(100, result.Score);
        Assert.Equal(4, result.Reasons.Count);
        Assert.Contains("نفس الموقع", result.Reasons);
    }

    [Fact]
    public void SwappedArgumentsAreRejected() =>
        Assert.Null(MatchingEngine.Evaluate(Report(ReportType.Found, "keys"), Report(ReportType.Lost, "keys")));
}

public class QueryRuleTests
{
    [Fact]
    public void NotHiddenAndActiveFilterByStatus()
    {
        var reports = Enum.GetValues<ReportStatus>().Select(s => new ItemReport { Status = s }).AsQueryable();
        Assert.Equal(4, reports.NotHidden().Count());
        Assert.Equal(3, reports.Active().Count());
    }

    [Theory]
    [InlineData(1, false, ReportStatus.Matched, 1)]
    [InlineData(2, false, ReportStatus.Matched, 0)]
    [InlineData(1, true, ReportStatus.Matched, 0)]
    [InlineData(1, false, ReportStatus.Hidden, 0)]
    [InlineData(1, false, ReportStatus.Returned, 0)]
    public void ClaimableByRequiresOwnerAndAvailableItem(int userId, bool dismissed, ReportStatus status, int expected)
    {
        var matches = new[]
        {
            new MatchSuggestion
            {
                IsDismissed = dismissed,
                LostReport = new ItemReport { ReporterId = 1 },
                FoundReport = new ItemReport { ReporterId = 9, Status = status }
            }
        }.AsQueryable();
        Assert.Equal(expected, matches.ClaimableBy(userId).Count());
    }
}

public class SmallTypeTests
{
    [Fact]
    public void UserIdComesFromTheNameIdentifierClaim() => Assert.Equal(42, Principals.For(42).GetUserId());

    [Fact]
    public void SessionStampIsStableAndThirtyTwoCharacters()
    {
        Assert.Equal(SessionStamp.Of("hash"), SessionStamp.Of("hash"));
        Assert.Equal(32, SessionStamp.Of("hash").Length);
    }

    [Theory]
    [InlineData(1, 13, 3, true)]
    [InlineData(3, 13, 3, false)]
    [InlineData(1, 0, 1, false)]
    public void PagedListComputesPages(int page, int total, int pages, bool hasNext)
    {
        var list = new PagedList<int>(Array.Empty<int>(), page, 6, total);
        Assert.Equal(pages, list.TotalPages);
        Assert.Equal(hasNext, list.HasNext);
    }

    [Fact]
    public void CollegeNamesAreUniqueAndRolesAreKnown()
    {
        Assert.Equal(Colleges.All.Count, Colleges.Names.Distinct().Count());
        Assert.Equal(new[] { AppRoles.User, AppRoles.Admin }, AppRoles.All);
    }

    [Fact]
    public void UploadPathsCreateTheConfiguredFolder()
    {
        var folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Storage:UploadsPath"] = folder }).Build();
        try
        {
            var paths = new UploadStoragePaths(new FakeEnvironment(), config);
            Assert.True(Directory.Exists(folder));
            Assert.Equal("/upload/a.jpg", paths.PublicUrl("a.jpg"));
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder); }
    }
}

public class ViewModelValidationTests
{
    private static List<ValidationResult> Validate(object model)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(model, new ValidationContext(model), results, validateAllProperties: true);
        return results;
    }

    private static UserSignSignUpViewModel SignUp(string password = "Password1", string confirm = "Password1") => new()
    {
        FullName = "طالب", CollegeName = Colleges.Names[0], UniversityEmail = "a@zu.edu.jo",
        Password = password, ConfirmPassword = confirm
    };

    [Fact]
    public void ValidSignUpPasses() => Assert.Empty(Validate(SignUp()));

    [Theory]
    [InlineData("short", "short")]
    [InlineData("Password1", "Password2")]
    public void WeakOrMismatchedPasswordFails(string password, string confirm) =>
        Assert.NotEmpty(Validate(SignUp(password, confirm)));

    [Fact]
    public void ReportRequiresTitleCategoryAndLocation() =>
        Assert.Equal(3, Validate(new ItemsCreateViewModel()).Count);

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    [InlineData(999, true)]
    [InlineData(1000, false)]
    public void CategoryOrderHasARange(int order, bool valid) =>
        Assert.Equal(valid, Validate(new CategoriesEditViewModel { NameAr = "فئة", DisplayOrder = order }).Count == 0);
}

public class RateLimitMiddlewareTests
{
    private sealed class Recorder(bool allow) : IDistributedRequestRateLimiter
    {
        public (string Policy, string Partition, int Limit)? Last;
        public Task<bool> TryAcquireAsync(string policy, string partition, int permitLimit, TimeSpan window)
        {
            Last = (policy, partition, permitLimit);
            return Task.FromResult(allow);
        }
    }

    private static DefaultHttpContext Context(string? policy, int? userId = null)
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse("10.0.0.5");
        if (userId is { } id) context.User = Principals.For(id);
        if (policy is not null)
            context.SetEndpoint(new Endpoint(_ => Task.CompletedTask,
                new EndpointMetadataCollection(new EnableRateLimitingAttribute(policy)), "test"));
        return context;
    }

    [Theory]
    [InlineData("auth", 7, "ip:10.0.0.5", 8)]
    [InlineData("verify", 7, "user:7", 10)]
    [InlineData("user-action", 7, "user:7", 12)]
    [InlineData("other", 7, "ip:10.0.0.5", 30)]
    public async Task EachPolicyHasItsPartitionAndLimit(string policy, int userId, string partition, int limit)
    {
        var limiter = new Recorder(true);
        var passed = false;
        var middleware = new DistributedRateLimitMiddleware(_ => { passed = true; return Task.CompletedTask; });

        await middleware.InvokeAsync(Context(policy, userId), limiter);

        Assert.True(passed);
        Assert.Equal((policy, partition, limit), limiter.Last);
    }

    [Fact]
    public async Task RejectedRequestGets429AndStops()
    {
        var context = Context("auth");
        var passed = false;
        var middleware = new DistributedRateLimitMiddleware(_ => { passed = true; return Task.CompletedTask; });

        await middleware.InvokeAsync(context, new Recorder(false));

        Assert.False(passed);
        Assert.Equal(429, context.Response.StatusCode);
        Assert.Equal("60", context.Response.Headers["Retry-After"].ToString());
    }

    [Fact]
    public async Task EndpointWithoutPolicyIsNotLimited()
    {
        var limiter = new Recorder(false);
        var passed = false;
        var middleware = new DistributedRateLimitMiddleware(_ => { passed = true; return Task.CompletedTask; });

        await middleware.InvokeAsync(Context(null), limiter);

        Assert.True(passed);
        Assert.Null(limiter.Last);
    }
}

public class PresenceTests
{
    [Fact]
    public async Task AreOnlineKeepsTheRequestedOrder()
    {
        var presence = new LocalOnlinePresence();
        await presence.ConnectedAsync(2, "c");
        Assert.Equal(new[] { false, true, false }, await presence.AreOnlineAsync(new[] { 1, 2, 3 }));
    }
}
