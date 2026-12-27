using StackExchange.Redis;
using System.Data;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.Extensions.FileProviders;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;
using UniFind.Data;
using UniFind.Hubs;
using UniFind.Services;

var builder = WebApplication.CreateBuilder(args);

if (!builder.Environment.IsDevelopment())
{
    var productionConnection = builder.Configuration.GetConnectionString("UniFindDb");
    if (string.IsNullOrWhiteSpace(productionConnection) || productionConnection.Contains("localdb", StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException("Set ConnectionStrings:UniFindDb to a production SQL Server connection string.");
    if (string.IsNullOrWhiteSpace(builder.Configuration["Redis:ConnectionString"]))
        throw new InvalidOperationException("Set Redis:ConnectionString for multi-instance SignalR production hosting.");
    if (string.IsNullOrWhiteSpace(builder.Configuration["Smtp:Host"]))
        throw new InvalidOperationException("Set Smtp:Host before enabling production account verification and password recovery.");
    var keyPath = builder.Configuration["DataProtection:KeysPath"];
    if (string.IsNullOrWhiteSpace(keyPath) || !Path.IsPathFullyQualified(keyPath))
        throw new InvalidOperationException("Set DataProtection:KeysPath to an absolute shared persistent volume path.");
    var uploadsPath = builder.Configuration["Storage:UploadsPath"];
    if (string.IsNullOrWhiteSpace(uploadsPath) || !Path.IsPathFullyQualified(uploadsPath))
        throw new InvalidOperationException("Set Storage:UploadsPath to an absolute shared RWX volume path for all replicas.");
}

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    var knownProxies = builder.Configuration.GetSection("ReverseProxy:KnownProxies").Get<string[]>() ?? Array.Empty<string>();
    foreach (var proxy in knownProxies)
        if (IPAddress.TryParse(proxy, out var address)) options.KnownProxies.Add(address);
});

builder.Services.AddControllersWithViews(o =>
{
    o.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
    o.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
});
var signalR = builder.Services.AddSignalR(options =>
{
    // Chat messages are capped at 1,000 characters; keep the transport envelope small too.
    options.MaximumReceiveMessageSize = 16 * 1024;
    options.ClientTimeoutInterval = TimeSpan.FromSeconds(45);
    options.KeepAliveInterval = TimeSpan.FromSeconds(15);
    options.MaximumParallelInvocationsPerClient = 1;
});

// Redis backplane is required when the app runs on multiple instances.
// Keep it optional for local development; production must provide Redis:ConnectionString.
var redisConnection = builder.Configuration["Redis:ConnectionString"];
if (!string.IsNullOrWhiteSpace(redisConnection))
{
    signalR.AddStackExchangeRedis(redisConnection, options =>
    {
        options.Configuration.ChannelPrefix = StackExchange.Redis.RedisChannel.Literal("UniFind");
    });
}

var dataProtectionPath = builder.Configuration["DataProtection:KeysPath"] ?? Path.Combine(builder.Environment.ContentRootPath, ".keys");
Directory.CreateDirectory(dataProtectionPath);
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(dataProtectionPath))
    .SetApplicationName("UniFind");

// On Windows dev machines, encrypt the key files at rest.
if (OperatingSystem.IsWindows() && builder.Environment.IsDevelopment())
    builder.Services.AddDataProtection().ProtectKeysWithDpapi();

builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
    options.Providers.Add<Microsoft.AspNetCore.ResponseCompression.BrotliCompressionProvider>();
    options.Providers.Add<Microsoft.AspNetCore.ResponseCompression.GzipCompressionProvider>();
});

// The application accepts small profile/item images only. Limit multipart buffering
// before MVC creates IFormFile instances (ImageStorage applies a second content limit).
builder.Services.Configure<FormOptions>(options =>
{
    options.MultipartBodyLengthLimit = 6 * 1024 * 1024;
    options.ValueCountLimit = 128;
    options.KeyLengthLimit = 2 * 1024;
    options.ValueLengthLimit = 16 * 1024;
});

builder.Services.AddSingleton<UploadStoragePaths>();
builder.Services.AddDbContextPool<ApplicationDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("UniFindDb"),
                         sql => sql.UseCompatibilityLevel(150)));

if (!string.IsNullOrWhiteSpace(redisConnection))
{
    builder.Services.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(redisConnection));
    builder.Services.AddSingleton<IOnlinePresence, RedisOnlinePresence>();
    builder.Services.AddSingleton<IChatMessageRateLimiter, RedisChatMessageRateLimiter>();
    builder.Services.AddSingleton<IDistributedRequestRateLimiter, RedisDistributedRequestRateLimiter>();
}
else
{
    builder.Services.AddSingleton<IOnlinePresence, LocalOnlinePresence>();
    builder.Services.AddSingleton<IChatMessageRateLimiter, LocalChatMessageRateLimiter>();
    builder.Services.AddSingleton<IDistributedRequestRateLimiter, LocalDistributedRequestRateLimiter>();
}

builder.Services.AddSingleton<ISecretHasher, Argon2Hasher>();
builder.Services.AddSingleton<ImageStorage>();
builder.Services.AddScoped<CodeTickets>();
builder.Services.AddScoped<VerificationService>();
builder.Services.AddScoped<HomeFeedService>();
builder.Services.AddScoped<AdminDashboardService>();
builder.Services.AddScoped<ProfileService>();
builder.Services.AddScoped<EmailVerification>();
builder.Services.AddScoped<MatchSuggestionService>();

builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.LoginPath = "/UserSign/Login";
        o.AccessDeniedPath = "/UserSign/Login";
        o.Cookie.Name = "unifind.auth";
        o.Cookie.HttpOnly = true;
        o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        o.Cookie.SameSite = SameSiteMode.Strict;
        o.ExpireTimeSpan = TimeSpan.FromDays(7);
        o.SlidingExpiration = true;
        o.Events.OnValidatePrincipal = async context =>
        {
            const string validationKey = "unifind:validated-at";
            var now = DateTimeOffset.UtcNow;
            if (context.Properties.Items.TryGetValue(validationKey, out var lastValue) &&
                DateTimeOffset.TryParse(lastValue, out var lastValidated) &&
                now - lastValidated < TimeSpan.FromMinutes(1))
                return;

            var idValue = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!int.TryParse(idValue, out var userId))
            {
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                return;
            }

            var db = context.HttpContext.RequestServices.GetRequiredService<ApplicationDbContext>();
            var account = await db.Users.AsNoTracking()
                .Where(user => user.Id == userId)
                .Select(user => new { user.FullName, user.UniversityEmail, user.Role, user.ImagePath, user.PasswordHash })
                .FirstOrDefaultAsync();
            if (account is null || context.Principal!.FindFirstValue(SessionStamp.ClaimType) != SessionStamp.Of(account.PasswordHash))
            {
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                return;
            }

            var identity = (ClaimsIdentity)context.Principal!.Identity!;
            foreach (var type in new[] { ClaimTypes.Name, ClaimTypes.Email, ClaimTypes.Role, "img" })
                foreach (var claim in identity.FindAll(type).ToList()) identity.RemoveClaim(claim);
            identity.AddClaim(new Claim(ClaimTypes.Name, account.FullName));
            identity.AddClaim(new Claim(ClaimTypes.Email, account.UniversityEmail));
            identity.AddClaim(new Claim(ClaimTypes.Role, account.Role));
            identity.AddClaim(new Claim("img", account.ImagePath ?? ""));
            context.Properties.Items[validationKey] = now.ToString("O");
            context.ShouldRenew = true;
        };
    });

builder.Services.AddAuthorization(o =>
    o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

    // Schema migrations must run once as a deployment/release step in production.
    // Running migrations from every replica during a 15k-user rollout can race.
    if (app.Environment.IsDevelopment())
    {
        if (db.Database.GetMigrations().Any()) await db.Database.MigrateAsync();
        else await db.Database.EnsureCreatedAsync();

        await DbSeeder.SeedAsync(db,
            scope.ServiceProvider.GetRequiredService<ISecretHasher>(),
            scope.ServiceProvider.GetRequiredService<MatchSuggestionService>());
    }

    await ReferenceDataSeeder.SeedAsync(db, app.Configuration, app.Environment);
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseForwardedHeaders();
app.UseHttpsRedirection();
if (!app.Environment.IsDevelopment()) app.UseResponseCompression();
var uploadPaths = app.Services.GetRequiredService<UploadStoragePaths>();
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(uploadPaths.Root),
    RequestPath = UploadStoragePaths.RequestPath
});
app.UseStaticFiles();
app.UseStatusCodePagesWithReExecute("/Home/HttpStatus", "?code={0}");
app.UseRouting();
app.UseAuthentication();
app.UseMiddleware<DistributedRateLimitMiddleware>();
app.UseAuthorization();

app.MapGet("/health/live", () => Results.Ok(new { status = "ok" }))
   .AllowAnonymous();
app.MapGet("/health/ready", async (ApplicationDbContext db, IServiceProvider services, UploadStoragePaths uploads, CancellationToken ct) =>
{
    try
    {
        if (!await db.Database.CanConnectAsync(ct) || !Directory.Exists(uploads.Root))
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);

        var redis = services.GetService<IConnectionMultiplexer>();
        if (!app.Environment.IsDevelopment() && (redis is null || !redis.IsConnected))
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        if (redis is not null)
            await redis.GetDatabase().PingAsync();

        return Results.Ok(new { status = "ready", database = "reachable", redis = redis?.IsConnected ?? false, uploads = "available" });
    }
    catch
    {
        return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
    }
}).AllowAnonymous();

app.MapHub<ChatHub>("/hubs/chat");

app.MapControllerRoute(name: "default", pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();