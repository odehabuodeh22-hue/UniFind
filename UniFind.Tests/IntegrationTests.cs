using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;
using UniFind.Controllers;
using UniFind.Data;
using UniFind.Hubs;
using UniFind.Models;
using UniFind.Models.Entities;
using UniFind.Models.Enums;
using UniFind.Services;
using UniFind.ViewModels;
using Xunit;

namespace UniFind.Tests;

/// <summary>
/// One in-memory SQLite database per test. Seed data: owner (1), finder (2), stranger (3), admin (4),
/// plus one lost report (owner) and one matching found report (finder).
/// </summary>
public abstract class DatabaseTest : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    protected readonly string Folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
    protected const int Owner = 1, Finder = 2, Stranger = 3, Admin = 4;
    protected const int Lost = 1, Found = 2;

    protected DatabaseTest()
    {
        _connection.Open();
        using var db = NewDb();
        db.Database.EnsureCreated();
        db.Users.AddRange(
            NewUser(Owner, "owner@zu.edu.jo"), NewUser(Finder, "finder@zu.edu.jo"),
            NewUser(Stranger, "stranger@zu.edu.jo"), NewUser(Admin, "admin@zu.edu.jo", AppRoles.Admin));
        db.Categories.Add(new Category { Id = 1, NameAr = "إلكترونيات", DisplayOrder = 1 });
        db.CampusLocations.Add(new CampusLocation { Id = 1, NameAr = "المكتبة", Latitude = 32.1, Longitude = 36.1 });
        db.ItemReports.AddRange(NewReport(Lost, ReportType.Lost, Owner), NewReport(Found, ReportType.Found, Finder));
        db.SaveChanges();
    }

    protected ApplicationDbContext NewDb() =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(_connection).Options);

    private static User NewUser(int id, string email, string role = AppRoles.User) => new()
    {
        Id = id, UniversityEmail = email, FullName = "user" + id, CollegeName = Colleges.Names[0],
        PasswordHash = "h:Password1", Role = role
    };

    protected static ItemReport NewReport(int id, ReportType type, int reporter) => new()
    {
        Id = id, ReferenceCode = $"ZU-{id:D8}", Type = type, Title = "iPhone 14", CategoryId = 1,
        CampusLocationId = 1, ReporterId = reporter, ImagePath = $"/upload/{id}.jpg",
        VerificationChallenge = type == ReportType.Found
            ? new VerificationChallenge { QuestionText = "اللون؟", AnswerHash = "h:ازرق" } : null
    };

    protected async Task<MatchSuggestion> AddMatchAsync()
    {
        using var db = NewDb();
        var match = new MatchSuggestion { LostReportId = Lost, FoundReportId = Found, Score = 90 };
        db.MatchSuggestions.Add(match);
        await db.SaveChangesAsync();
        return match;
    }

    protected async Task<Guid> AddThreadAsync(bool unlocked = true)
    {
        var match = await AddMatchAsync();
        using var db = NewDb();
        var thread = new ChatThread
        { MatchSuggestionId = match.Id, OwnerId = Owner, FinderId = Finder, IsUnlocked = unlocked };
        db.ChatThreads.Add(thread);
        await db.SaveChangesAsync();
        return thread.Id;
    }

    protected UploadStoragePaths Uploads() => new(new FakeEnvironment(), new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { ["Storage:UploadsPath"] = Folder }).Build());

    internal static T As<T>(T controller, int userId, string role = AppRoles.User,
        IServiceProvider? services = null) where T : Controller
    {
        var http = new DefaultHttpContext { User = Principals.For(userId, role) };
        if (services is not null) http.RequestServices = services;
        controller.ControllerContext = new ControllerContext { HttpContext = http };
        controller.TempData = new TempDataDictionary(http, new FakeTempDataProvider());
        controller.Url = new UrlHelper(new ActionContext(http, new RouteData(), new ActionDescriptor()));
        return controller;
    }

    public void Dispose()
    {
        _connection.Dispose();
        if (Directory.Exists(Folder)) Directory.Delete(Folder, true);
    }
}

public class MatchSuggestionServiceTests : DatabaseTest
{
    [Fact]
    public async Task RemovingOneSideReturnsTheOtherToActive()
    {
        await AddThreadAsync();
        using (var db = NewDb())
        {
            foreach (var r in await db.ItemReports.ToListAsync()) r.Status = ReportStatus.Verified;
            await db.SaveChangesAsync();
        }

        using (var db = NewDb())
            await ReportCleanup.RemoveReportsAsync(db, new[] { Lost });

        using var check = NewDb();
        Assert.Equal(ReportStatus.Active, (await check.ItemReports.SingleAsync()).Status);
    }

    [Fact]
    public async Task GenerateCreatesOneSuggestionAndMarksBothMatched()
    {
        using (var db = NewDb())
        {
            var best = await new MatchSuggestionService(db).GenerateAsync(Lost);
            Assert.NotNull(best);
            Assert.NotEmpty(MatchSuggestionService.ParseReasons(best.ReasonsJson));
        }
        using (var db = NewDb())
            Assert.Null(await new MatchSuggestionService(db).GenerateAsync(Lost));

        using var check = NewDb();
        Assert.Equal(1, await check.MatchSuggestions.CountAsync());
        Assert.All(await check.ItemReports.ToListAsync(), r => Assert.Equal(ReportStatus.Matched, r.Status));
    }

    [Fact]
    public async Task OwnReportsAreNeverMatched()
    {
        using var db = NewDb();
        (await db.ItemReports.FindAsync(Found))!.ReporterId = Owner;
        await db.SaveChangesAsync();
        Assert.Null(await new MatchSuggestionService(db).GenerateAsync(Lost));
    }

    [Fact]
    public async Task ReferenceCodesHaveEightDigits()
    {
        using var db = NewDb();
        Assert.Matches(@"^ZU-\d{8}$", await ReferenceCodes.NextAsync(db));
    }
}

public class VerificationAndMatchesTests : DatabaseTest
{
    // ClaimAsync's answer check uses SQL Server locking hints (UPDLOCK), which SQLite cannot run.
    // Those paths need a SQL Server test database.

    [Fact]
    public async Task OnlyTheLostItemOwnerCanLoadAMatch()
    {
        var match = await AddMatchAsync();
        using var db = NewDb();
        var service = new VerificationService(db, new FakeHasher());
        Assert.NotNull(await service.LoadAsync(match.Id, Owner));
        Assert.Null(await service.LoadAsync(match.Id, Finder));
        Assert.Null(await service.LoadAsync(match.Id, Stranger));
    }

    [Fact]
    public async Task ClaimWithoutAChallengeIsNotFound()
    {
        using var db = NewDb();
        var match = new MatchSuggestion { FoundReport = new ItemReport() };
        var result = await new VerificationService(db, new FakeHasher()).ClaimAsync(match, "x");
        Assert.Equal(ClaimOutcome.NotFound, result.Outcome);
    }

    [Fact]
    public async Task ExpiredLockIsClearedInTheDatabase()
    {
        using (var db = NewDb())
        {
            var challenge = await db.VerificationChallenges.SingleAsync();
            challenge.FailedAttempts = 3;
            challenge.LockedUntil = DateTime.UtcNow.AddMinutes(-1);
            await db.SaveChangesAsync();
            await new VerificationService(db, new FakeHasher()).ResetLockIfExpiredAsync(challenge);
        }
        using var check = NewDb();
        Assert.Equal(0, (await check.VerificationChallenges.SingleAsync()).FailedAttempts);
    }

    [Fact]
    public async Task VerifyPageNeverExposesTheFoundItemPhoto()
    {
        var match = await AddMatchAsync();
        using var db = NewDb();
        var controller = As(new MatchesController(db, new VerificationService(db, new FakeHasher())), Owner);

        var view = Assert.IsType<ViewResult>(await controller.Verify(match.Id));
        var vm = Assert.IsType<MatchesVerifyViewModel>(view.Model);

        Assert.Null(vm.MatchedItem.ImagePath);
        Assert.Equal(ClaimLockout.MaxAttempts, vm.RemainingAttempts);
    }

    [Fact]
    public async Task DismissHidesTheMatchFromItsOwnerOnly()
    {
        var match = await AddMatchAsync();
        using var db = NewDb();
        var service = new VerificationService(db, new FakeHasher());

        Assert.IsType<NotFoundResult>(await As(new MatchesController(db, service), Stranger).Dismiss(match.Id));
        Assert.IsType<RedirectToActionResult>(await As(new MatchesController(db, service), Owner).Dismiss(match.Id));
        Assert.Null(await service.LoadAsync(match.Id, Owner));
    }
}

public class ItemsControllerTests : DatabaseTest
{
    private ItemsController Controller(ApplicationDbContext db, int userId, string role = AppRoles.User) =>
        As(new ItemsController(db, new FakeHasher(), new ImageStorage(), Uploads(), new MatchSuggestionService(db)),
            userId, role);

    [Theory]
    [InlineData(Stranger, AppRoles.User, false)]
    [InlineData(Finder, AppRoles.User, true)]
    [InlineData(Admin, AppRoles.Admin, true)]
    public async Task FoundItemPhotoIsPrivate(int userId, string role, bool visible)
    {
        using var db = NewDb();
        var view = Assert.IsType<ViewResult>(await Controller(db, userId, role).Details(Found));
        var vm = Assert.IsType<ItemsDetailsViewModel>(view.Model);
        Assert.Equal(visible, vm.Item.ImagePath is not null);
    }

    [Fact]
    public async Task StrangerCannotEditOrDeleteAReport()
    {
        using var db = NewDb();
        var controller = Controller(db, Stranger);
        Assert.IsType<NotFoundResult>(await controller.Edit(Lost));
        Assert.IsType<NotFoundResult>(await controller.DeleteConfirmed(Lost));
        Assert.Equal(2, await db.ItemReports.CountAsync());
    }

    [Fact]
    public async Task FoundReportRequiresASecretQuestionAndAnswer()
    {
        using var db = NewDb();
        var controller = Controller(db, Finder);
        var vm = new ItemsCreateViewModel
        { Type = ReportType.Found, Title = "محفظة", CategoryId = 1, CampusLocationId = 1 };

        Assert.IsType<ViewResult>(await controller.Create(vm));

        Assert.False(controller.ModelState.IsValid);
        Assert.Equal(2, await db.ItemReports.CountAsync());
    }

    [Fact]
    public async Task CreateStoresANormalizedHashedAnswer()
    {
        using var db = NewDb();
        var vm = new ItemsCreateViewModel
        {
            Type = ReportType.Found, Title = " محفظة ", CategoryId = 1, CampusLocationId = 1,
            SecretQuestion = "اللون؟", SecretAnswer = " أزرق "
        };

        Assert.IsType<RedirectToActionResult>(await Controller(db, Finder).Create(vm));

        var saved = await db.ItemReports.Include(r => r.VerificationChallenge).SingleAsync(r => r.Title == "محفظة");
        Assert.Equal("h:ازرق", saved.VerificationChallenge!.AnswerHash);
    }

    [Fact]
    public async Task UsersCanFlagOthersReportsButNotTheirOwn()
    {
        using var db = NewDb();
        Assert.IsType<NotFoundResult>(await Controller(db, Owner).Flag(Lost));
        Assert.IsType<RedirectToActionResult>(await Controller(db, Stranger).Flag(Lost));
        Assert.NotNull((await db.ItemReports.FindAsync(Lost))!.FlagReason);
    }

    [Fact]
    public async Task DeletingAReportRemovesItsChatMatchAndChallenge()
    {
        var threadId = await AddThreadAsync();
        using (var seed = NewDb())
        {
            seed.ChatMessages.Add(new ChatMessage
            { ThreadId = threadId, SenderId = Owner, MessageId = Guid.NewGuid(), Body = "مرحبا" });
            await seed.SaveChangesAsync();
        }
        using (var db = NewDb())
            Assert.IsType<RedirectToActionResult>(await Controller(db, Finder).DeleteConfirmed(Found));

        using var check = NewDb();
        Assert.Equal(1, await check.ItemReports.CountAsync());
        Assert.Empty(check.MatchSuggestions.ToList());
        Assert.Empty(check.ChatThreads.ToList());
        Assert.Empty(check.ChatMessages.ToList());
        Assert.Empty(check.VerificationChallenges.ToList());
    }
}

public class ChatTests : DatabaseTest
{
    private sealed class HubContext(FakeClients clients) : IHubContext<ChatHub>
    {
        public IHubClients Clients => clients;
        public IGroupManager Groups { get; } = new FakeGroups();
    }

    private static ChatHub Hub(ApplicationDbContext db, int userId, FakeClients clients) =>
        new(db, new LocalOnlinePresence(), new LocalChatMessageRateLimiter())
        { Context = new FakeHubCallerContext(userId), Clients = clients, Groups = new FakeGroups() };

    [Fact]
    public async Task StrangerCannotJoinOrSend()
    {
        var id = await AddThreadAsync();
        using var db = NewDb();
        using var hub = Hub(db, Stranger, new FakeClients());
        await Assert.ThrowsAsync<HubException>(() => hub.JoinThread(id));
        await Assert.ThrowsAsync<HubException>(() => hub.SendMessage(id, Guid.NewGuid(), "hi"));
    }

    [Fact]
    public async Task LockedThreadCannotBeJoined()
    {
        var id = await AddThreadAsync(unlocked: false);
        using var db = NewDb();
        using var hub = Hub(db, Owner, new FakeClients());
        await Assert.ThrowsAsync<HubException>(() => hub.JoinThread(id));
    }

    [Fact]
    public async Task RepeatedMessageIdIsStoredAndBroadcastOnce()
    {
        var id = await AddThreadAsync();
        using var db = NewDb();
        var clients = new FakeClients();
        using var hub = Hub(db, Owner, clients);
        var messageId = Guid.NewGuid();

        await hub.SendMessage(id, messageId, "  مرحبا  ");
        await hub.SendMessage(id, messageId, "مرحبا");

        Assert.Equal("مرحبا", (await db.ChatMessages.SingleAsync()).Body);
        Assert.Single(clients.Proxy.Sent);
    }

    [Fact]
    public async Task MessageMovesFromSentToDeliveredToRead()
    {
        var id = await AddThreadAsync();
        var presence = new LocalOnlinePresence();
        ChatHub As(ApplicationDbContext context, int userId) =>
            new(context, presence, new LocalChatMessageRateLimiter())
            { Context = new FakeHubCallerContext(userId), Clients = new FakeClients(), Groups = new FakeGroups() };

        async Task<ChatMessage> Stored()
        {
            using var db = NewDb();
            return await db.ChatMessages.SingleAsync();
        }

        using (var db = NewDb())
            await As(db, Owner).SendMessage(id, Guid.NewGuid(), "hi");
        Assert.Null((await Stored()).DeliveredAt);

        using (var db = NewDb())
            await As(db, Finder).OnConnectedAsync();
        Assert.NotNull((await Stored()).DeliveredAt);
        Assert.Null((await Stored()).ReadAt);

        using (var db = NewDb())
            await As(db, Owner).MarkRead(id);
        Assert.Null((await Stored()).ReadAt);

        using (var db = NewDb())
            await As(db, Finder).MarkRead(id);
        Assert.NotNull((await Stored()).ReadAt);
    }

    [Theory]
    [InlineData("   ")]
    [InlineData(null)]
    public async Task EmptyMessageIsRejected(string? body)
    {
        var id = await AddThreadAsync();
        using var db = NewDb();
        using var hub = Hub(db, Owner, new FakeClients());
        await Assert.ThrowsAsync<HubException>(() => hub.SendMessage(id, Guid.NewGuid(), body!));
    }

    [Fact]
    public async Task OnlyTheOwnerCanCloseAndClosedThreadsRejectMessages()
    {
        var id = await AddThreadAsync();
        var clients = new FakeClients();
        using (var db = NewDb())
        {
            var finder = As(new ChatController(db, new HubContext(clients), new LocalOnlinePresence()), Finder);
            Assert.IsType<NotFoundResult>(await finder.MarkReturned(id));
            var owner = As(new ChatController(db, new HubContext(clients), new LocalOnlinePresence()), Owner);
            Assert.IsType<RedirectToActionResult>(await owner.MarkReturned(id));
        }
        using var check = NewDb();
        Assert.All(await check.ItemReports.ToListAsync(), r => Assert.Equal(ReportStatus.Returned, r.Status));
        Assert.Equal("ThreadClosed", Assert.Single(clients.Proxy.Sent).Method);
        using var hub = Hub(check, Owner, clients);
        await Assert.ThrowsAsync<HubException>(() => hub.SendMessage(id, Guid.NewGuid(), "hi"));
    }
}

public class AccountTests : DatabaseTest
{
    private readonly FakeAuthentication _auth = new();
    private readonly FakeLogger<EmailVerification> _log = new();
    private readonly EphemeralDataProtectionProvider _protection = new();

    private EmailVerification Verification(ApplicationDbContext db) => new(_protection, new CodeTickets(db),
        new ConfigurationBuilder().Build(), new FakeEnvironment(), _log);

    private UserSignController Controller(ApplicationDbContext db, int userId = 0)
    {
        var services = new ServiceCollection().AddSingleton<IAuthenticationService>(_auth).BuildServiceProvider();
        var profiles = new ProfileService(db, new ImageStorage(), Uploads());
        return As(new UserSignController(db, new FakeHasher(), new ImageStorage(), Uploads(),
            new ConfigurationBuilder().Build(), Verification(db), new CodeTickets(db), profiles),
            userId, services: services);
    }

    private static UserSignLoginViewModel Login(string password, string? returnUrl = null) =>
        new() { UniversityEmail = " OWNER@zu.edu.jo ", Password = password, ReturnUrl = returnUrl };

    [Fact]
    public async Task FiveWrongPasswordsLockEvenTheRightOne()
    {
        using var db = NewDb();
        for (var i = 0; i < AccountLockout.MaxFailures; i++)
            await Controller(db).Login(Login("wrong"));

        Assert.IsType<ViewResult>(await Controller(db).Login(Login("Password1")));
        Assert.Null(_auth.SignedIn);
    }

    [Theory]
    [InlineData("https://evil.example", false)]
    [InlineData("//evil.example", false)]
    [InlineData("/Items", true)]
    public async Task LoginOnlyFollowsLocalReturnUrls(string returnUrl, bool followed)
    {
        using var db = NewDb();
        var result = await Controller(db).Login(Login("Password1", returnUrl));
        Assert.Equal(followed, result is LocalRedirectResult);
        Assert.NotNull(_auth.SignedIn);
    }

    [Fact]
    public async Task SignUpRejectsAnOutsideEmailDomain()
    {
        using var db = NewDb();
        var controller = Controller(db);
        await controller.SignUp(new UserSignSignUpViewModel
        { FullName = "x", CollegeName = Colleges.Names[0], UniversityEmail = "a@gmail.com", Password = "Password1" });
        Assert.False(controller.ModelState.IsValid);
        Assert.Empty(db.PendingCodes.ToList());
    }

    [Fact]
    public async Task VerificationCookieCanBeReadBackAndTamperingFails()
    {
        using var db = NewDb();
        var verification = Verification(db);
        var response = new DefaultHttpContext().Response;
        await verification.StartAsync(response, EmailVerification.Reset, "a@zu.edu.jo", "p");
        var cookie = response.Headers["Set-Cookie"].ToString().Split(';')[0];

        var request = new DefaultHttpContext().Request;
        request.Headers["Cookie"] = cookie;
        Assert.NotNull(verification.Read(request, EmailVerification.Reset));
        Assert.Null(verification.Read(request, EmailVerification.SignUp));

        var tampered = new DefaultHttpContext().Request;
        tampered.Headers["Cookie"] = "unifind.reset=not-protected";
        Assert.Null(verification.Read(tampered, EmailVerification.Reset));
        Assert.Contains("a@zu.edu.jo", Assert.Single(_log.Messages));
    }

    [Fact]
    public async Task ExportContainsOnlyTheUsersOwnData()
    {
        using var db = NewDb();
        var bytes = await new ProfileService(db, new ImageStorage(), Uploads()).ExportAsync(Owner);
        var json = System.Text.Encoding.UTF8.GetString(bytes);
        Assert.Contains("owner@zu.edu.jo", json);
        Assert.Contains("ZU-00000001", json);
        Assert.DoesNotContain("ZU-00000002", json);
        Assert.DoesNotContain("PasswordHash", json);
    }

    [Fact]
    public async Task DeletingAnAccountRemovesItsReportsAndThreads()
    {
        await AddThreadAsync();
        using (var db = NewDb())
            await new ProfileService(db, new ImageStorage(), Uploads()).DeleteAsync(Owner);

        using var check = NewDb();
        Assert.Null(await check.Users.FindAsync(Owner));
        Assert.Equal(Found, (await check.ItemReports.SingleAsync()).Id);
        Assert.Empty(check.ChatThreads.ToList());
    }

    [Fact]
    public async Task ProfileShowsTheTimelineOfAMatchedReport()
    {
        var threadId = await AddThreadAsync();
        using var db = NewDb();
        var profile = await new ProfileService(db, new ImageStorage(), Uploads()).GetAsync(Owner);
        var report = Assert.Single(profile.ActiveReports);
        Assert.Equal(90, report.MatchScore);
        Assert.Equal(threadId, report.ThreadId);
    }
}

public class FeedAndAdminTests : DatabaseTest
{
    [Fact]
    public async Task FeedHidesOtherPeoplesFoundPhotos()
    {
        using var db = NewDb();
        var feed = await new HomeFeedService(db).FeedAsync(Owner, null, null, null, -5);
        Assert.Equal(1, feed.Items.Page);
        Assert.Equal(2, feed.CountAll);
        Assert.Null(feed.Items.Items.Single(i => i.Type == ReportType.Found).ImagePath);
    }

    [Theory]
    [InlineData("iPhone", 2)]
    [InlineData("المكتبة", 2)]
    [InlineData("إلكترونيات", 2)]
    [InlineData("nothing", 0)]
    public async Task FeedSearchesTitleLocationAndCategory(string query, int expected)
    {
        using var db = NewDb();
        Assert.Equal(expected, (await new HomeFeedService(db).FeedAsync(Owner, query, null, null, 1)).CountAll);
    }

    [Fact]
    public async Task DashboardCountsReturnsAndFlags()
    {
        using var db = NewDb();
        var lost = (await db.ItemReports.FindAsync(Lost))!;
        lost.Status = ReportStatus.Returned;
        lost.ReturnedAt = lost.CreatedAt.AddHours(10);
        (await db.ItemReports.FindAsync(Found))!.FlagReason = "spam";
        await db.SaveChangesAsync();

        var dashboard = await new AdminDashboardService(db).BuildAsync(Admin);

        Assert.Equal(50, dashboard.Metrics.ReturnRatePercent);
        Assert.Equal(10, dashboard.Metrics.AvgReturnHours);
        Assert.Equal(1, dashboard.Metrics.PendingReview);
        Assert.Equal(100, Assert.Single(dashboard.Hotspots).Percent);
    }

    [Theory]
    [InlineData("remove")]
    [InlineData("hideimage")]
    [InlineData("dismiss")]
    public async Task ModerationClearsTheFlagAndIsAudited(string decision)
    {
        using var db = NewDb();
        (await db.ItemReports.FindAsync(Found))!.FlagReason = "spam";
        await db.SaveChangesAsync();
        var controller = As(new AdminController(db, new AdminDashboardService(db), new ImageStorage(), Uploads()), Admin, AppRoles.Admin);

        await controller.Resolve(Found, decision);

        Assert.Null((await db.ItemReports.FindAsync(Found))!.FlagReason);
        Assert.Single(db.AuditLogs.ToList());
    }

    [Fact]
    public async Task UsedCategoryCannotBeDeleted()
    {
        using var db = NewDb();
        var controller = As(new CategoriesController(db), Admin, AppRoles.Admin);
        await controller.DeleteConfirmed(1);
        Assert.Single(db.Categories.ToList());
    }

    [Fact]
    public async Task DuplicateCategoryNameIsRejected()
    {
        using var db = NewDb();
        var controller = As(new CategoriesController(db), Admin, AppRoles.Admin);
        await controller.Create(new CategoriesEditViewModel { NameAr = " إلكترونيات " });
        Assert.False(controller.ModelState.IsValid);
        Assert.Single(db.Categories.ToList());
    }

    [Fact]
    public async Task AdminCannotRemoveTheirOwnRoleOrAccount()
    {
        using var db = NewDb();
        var controller = As(new UsersController(db, new ImageStorage(), Uploads()), Admin, AppRoles.Admin);
        await controller.Edit(new UsersEditViewModel
        { Id = Admin, FullName = "a", CollegeName = Colleges.Names[0], Role = AppRoles.User });
        await controller.DeleteConfirmed(Admin);

        Assert.False(controller.ModelState.IsValid);
        Assert.Equal(AppRoles.Admin, (await db.Users.AsNoTracking().SingleAsync(u => u.Id == Admin)).Role);
    }

    [Theory]
    [InlineData(200.0)]
    [InlineData(double.NaN)]
    public async Task SeederRejectsInvalidCoordinates(double latitude)
    {
        using var db = NewDb();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["CampusLocations:0:NameAr"] = "بوابة",
            ["CampusLocations:0:Latitude"] = latitude.ToString(System.Globalization.CultureInfo.InvariantCulture)
        }).Build();
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => ReferenceDataSeeder.SeedAsync(db, config, new FakeEnvironment()));
    }
}

public sealed class SecurityAndFileTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
    private readonly ImageStorage _images = new();

    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, true); }

    [Fact]
    public void Argon2SaltsHashesAndVerifies()
    {
        var hasher = new Argon2Hasher();
        var first = hasher.Hash("secret");
        Assert.NotEqual(first, hasher.Hash("secret"));
        Assert.True(hasher.Verify("secret", first));
        Assert.False(hasher.Verify("Secret", first));
    }

    [Theory]
    [InlineData("")]
    [InlineData("no-dot")]
    [InlineData("!!!.???")]
    [InlineData("YWJj.YWJj")]
    public void Argon2RejectsMalformedHashes(string stored) =>
        Assert.False(new Argon2Hasher().Verify("secret", stored));

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    [InlineData(ImageStorage.MaxBytes + 1)]
    public async Task InvalidUploadsAreRejected(int size) =>
        await Assert.ThrowsAsync<InvalidDataException>(
            () => _images.SaveAsync(new MemoryStream(new byte[size]), _folder));

    [Fact]
    public async Task LargeImageIsResizedAndSavedAsJpeg()
    {
        using var bitmap = new SKBitmap(2000, 1000);
        bitmap.Erase(SKColors.Blue);
        using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);

        var name = await _images.SaveAsync(new MemoryStream(png.ToArray()), _folder);

        Assert.EndsWith(".jpg", name);
        using var saved = SKBitmap.Decode(Path.Combine(_folder, name));
        Assert.Equal((1280, 640), (saved.Width, saved.Height));
    }

    [Fact]
    public void DeleteOnlyTouchesFilesInsideTheUploadFolder()
    {
        var uploads = Path.Combine(_folder, "upload");
        Directory.CreateDirectory(uploads);
        var outside = Path.Combine(_folder, "keep.txt");
        var inside = Path.Combine(uploads, "a.jpg");
        File.WriteAllText(outside, "x");
        File.WriteAllText(inside, "x");

        _images.Delete("/upload/../keep.txt", uploads);
        _images.Delete("/upload/a.jpg", uploads);

        Assert.True(File.Exists(outside));
        Assert.False(File.Exists(inside));
    }
}
