using System.Net;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;

namespace UniFind.Services;

public sealed record PendingSignUp(string FullName, string CollegeName, string PasswordHash);

public sealed class EmailVerification
{
    public const string SignUp = "signup";
    public const string Reset = "reset";
    private readonly IDataProtector _protector;
    private readonly CodeTickets _tickets;
    private readonly IConfiguration _config;
    private readonly IWebHostEnvironment _env;
    private readonly ILogger<EmailVerification> _log;

    public EmailVerification(IDataProtectionProvider provider, CodeTickets tickets, IConfiguration config,
                             IWebHostEnvironment env, ILogger<EmailVerification> log)
    {
        _protector = provider.CreateProtector("UniFind.Codes");
        _tickets = tickets; _config = config; _env = env; _log = log;
    }

    private static string Cookie(string purpose) => "unifind." + purpose;

    public async Task StartAsync(HttpResponse response, string purpose, string email, string payload, bool send = true)
    {
        var ticket = await _tickets.IssueAsync(purpose, email, payload, DateTime.UtcNow);
        if (ticket is not null && send) await SendAsync(email, ticket.Value.Code);
        // عند استنفاد الحد نعيد الرد نفسه بمعرّف لا يطابق شيئاً
        var id = ticket?.Id ?? Guid.NewGuid();
        response.Cookies.Append(Cookie(purpose), _protector.Protect(id.ToString("N")),
            new CookieOptions { HttpOnly = true, Secure = true, SameSite = SameSiteMode.Strict, MaxAge = CodeTickets.Lifetime });
    }

    public Guid? Read(HttpRequest request, string purpose)
    {
        if (!request.Cookies.TryGetValue(Cookie(purpose), out var value)) return null;
        try { return Guid.TryParse(_protector.Unprotect(value), out var id) ? id : null; }
        catch (CryptographicException) { return null; }
    }

    public void Clear(HttpResponse response, string purpose) => response.Cookies.Delete(Cookie(purpose));

    public static PendingSignUp? ParseSignUp(string payload) => JsonSerializer.Deserialize<PendingSignUp>(payload);

    private async Task SendAsync(string to, string code)
    {
        var host = _config["Smtp:Host"];
        if (string.IsNullOrWhiteSpace(host))
        {
            if (!_env.IsDevelopment()) throw new InvalidOperationException("Smtp:Host is not configured.");
            _log.LogWarning("رمز التأكيد لـ {Email}: {Code}", to, code);
            return;
        }
        using var client = new SmtpClient(host, _config.GetValue("Smtp:Port", 587))
        {
            EnableSsl = true,
            Credentials = new NetworkCredential(_config["Smtp:User"], _config["Smtp:Password"])
        };
        using var mail = new MailMessage(_config["Smtp:From"] ?? _config["Smtp:User"]!, to,
            "رمز تأكيد UniFind", $"رمز التأكيد: {code}\nصالح لمدة 10 دقائق.");
        await client.SendMailAsync(mail);
    }
}
