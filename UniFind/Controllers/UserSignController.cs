using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using UniFind.Data;
using UniFind.Models;
using UniFind.Models.Entities;
using UniFind.Models.Enums;
using UniFind.Services;
using UniFind.ViewModels;

namespace UniFind.Controllers;

public class UserSignController : Controller
{

    private readonly ApplicationDbContext _db;
    private readonly ISecretHasher _hasher;
    private readonly ImageStorage _images;
    private readonly UploadStoragePaths _uploads;
    private readonly string _allowedDomain;
    private readonly EmailVerification _verification;
    private readonly CodeTickets _tickets;
    private readonly ProfileService _profiles;

    public UserSignController(ApplicationDbContext db, ISecretHasher hasher, ImageStorage images, UploadStoragePaths uploads,
                              IConfiguration config,
                              EmailVerification verification, CodeTickets tickets, ProfileService profiles)
    {
        _verification = verification;
        _tickets = tickets;
        _profiles = profiles;
        _db = db; _hasher = hasher; _images = images; _uploads = uploads;
        _allowedDomain = "@" + (config["AllowedEmailDomain"] ?? "zu.edu.jo");
    }

    [HttpGet, AllowAnonymous]
    public IActionResult SignUp() => View(new UserSignSignUpViewModel());

    [HttpPost, AllowAnonymous, ValidateAntiForgeryToken, EnableRateLimiting("auth")]
    public async Task<IActionResult> SignUp(UserSignSignUpViewModel vm)
    {
        var email = vm.UniversityEmail?.Trim().ToLowerInvariant() ?? "";

        if (!email.EndsWith(_allowedDomain))
            ModelState.AddModelError(nameof(vm.UniversityEmail), $"استخدم بريدك الرسمي {_allowedDomain} لتوثيق هويتك");
        else if (await _db.Users.AnyAsync(u => u.UniversityEmail == email))
            ModelState.AddModelError(nameof(vm.UniversityEmail), "هذا البريد مسجّل مسبقاً");

        if (!Colleges.Names.Contains(vm.CollegeName))
            ModelState.AddModelError(nameof(vm.CollegeName), "اختر كليتك من القائمة");

        if (!ModelState.IsValid) return View(vm);

        // لا ملفات ولا حساب قبل إثبات ملكية البريد؛ الصورة تُضاف لاحقاً من الملف الشخصي
        var payload = JsonSerializer.Serialize(new PendingSignUp(vm.FullName.Trim(), vm.CollegeName.Trim(), _hasher.Hash(vm.Password)));
        await _verification.StartAsync(Response, EmailVerification.SignUp, email, payload);
        return RedirectToAction(nameof(ConfirmEmail));
    }

    [HttpGet, AllowAnonymous]
    public IActionResult ConfirmEmail() =>
        _verification.Read(Request, EmailVerification.SignUp) is null ? RedirectToAction(nameof(SignUp)) : View();

    [HttpPost, AllowAnonymous, ValidateAntiForgeryToken, EnableRateLimiting("auth")]
    public async Task<IActionResult> ConfirmEmail(string? code)
    {
        if (_verification.Read(Request, EmailVerification.SignUp) is not { } id) return RedirectToAction(nameof(SignUp));

        var ticket = await _tickets.RedeemAsync(id, EmailVerification.SignUp, code, DateTime.UtcNow);
        var pending = ticket is null ? null : EmailVerification.ParseSignUp(ticket.Payload);
        if (ticket is null || pending is null)
        {
            ModelState.AddModelError("", "الرمز غير صحيح أو انتهت صلاحيته.");
            return View();
        }
        if (await _db.Users.AnyAsync(u => u.UniversityEmail == ticket.Email))
            return RedirectToAction(nameof(Login));

        var user = new User
        {
            UniversityEmail = ticket.Email, FullName = pending.FullName, CollegeName = pending.CollegeName,
            PasswordHash = pending.PasswordHash, Role = AppRoles.User
        };
        _db.Users.Add(user);
        await _db.SaveChangesAsync();
        _verification.Clear(Response, EmailVerification.SignUp);
        await SignInAsync(user, false);
        TempData["Success"] = "أهلاً بك في UniFind الزرقاء!";
        return RedirectToAction("Index", "Home");
    }

    [HttpGet, AllowAnonymous]
    public IActionResult ForgotPassword() => View();

    [HttpPost, AllowAnonymous, ValidateAntiForgeryToken, EnableRateLimiting("auth")]
    public async Task<IActionResult> ForgotPassword(string? email)
    {
        email = (email ?? "").Trim().ToLowerInvariant();
        if (email.Length is 0 or > 120) return View();
        var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.UniversityEmail == email);
        // نفس الرد سواء كان البريد مسجلاً أم لا
        await _verification.StartAsync(Response, EmailVerification.Reset, email,
            user is null ? "" : SessionStamp.Of(user.PasswordHash), send: user is not null);
        return RedirectToAction(nameof(ResetPassword));
    }

    [HttpGet, AllowAnonymous]
    public IActionResult ResetPassword() =>
        _verification.Read(Request, EmailVerification.Reset) is null ? RedirectToAction(nameof(ForgotPassword)) : View();

    [HttpPost, AllowAnonymous, ValidateAntiForgeryToken, EnableRateLimiting("auth")]
    public async Task<IActionResult> ResetPassword(string? code, string? password)
    {
        if (_verification.Read(Request, EmailVerification.Reset) is not { } id) return RedirectToAction(nameof(ForgotPassword));
        if (password is null || password.Length < 8)
        {
            ModelState.AddModelError("", "كلمة المرور 8 أحرف على الأقل.");
            return View();
        }
        var ticket = await _tickets.RedeemAsync(id, EmailVerification.Reset, code, DateTime.UtcNow);
        var user = ticket is null ? null : await _db.Users.FirstOrDefaultAsync(u => u.UniversityEmail == ticket.Email);
        if (ticket is null || user is null || SessionStamp.Of(user.PasswordHash) != ticket.Payload)
        {
            ModelState.AddModelError("", "الرمز غير صحيح أو انتهت صلاحيته.");
            return View();
        }
        user.PasswordHash = _hasher.Hash(password);
        AccountLockout.Reset(user);
        await _db.SaveChangesAsync();
        _verification.Clear(Response, EmailVerification.Reset);
        TempData["Success"] = "تم تغيير كلمة المرور.";
        return RedirectToAction(nameof(Login));
    }

    [HttpGet, AllowAnonymous]
    public IActionResult Login(string? returnUrl = null) =>
        User.Identity?.IsAuthenticated == true ? RedirectToAction("Index", "Home")
                                               : View(new UserSignLoginViewModel { ReturnUrl = returnUrl });

    [HttpPost, AllowAnonymous, ValidateAntiForgeryToken, EnableRateLimiting("auth")]
    public async Task<IActionResult> Login(UserSignLoginViewModel vm)
    {
        if (!ModelState.IsValid) return View(vm);

        var email = vm.UniversityEmail.Trim().ToLowerInvariant();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.UniversityEmail == email);

        if (user is not null && AccountLockout.IsLocked(user, DateTime.UtcNow))
        {
            ModelState.AddModelError("", "تم قفل الحساب مؤقتاً بسبب محاولات متكررة. حاول لاحقاً.");
            return View(vm);
        }

        if (user is null || !_hasher.Verify(vm.Password, user.PasswordHash))
        {
            if (user is not null)
            {
                AccountLockout.RegisterFailure(user, DateTime.UtcNow);
                await _db.SaveChangesAsync();
            }
            ModelState.AddModelError("", "البريد الجامعي أو كلمة المرور غير صحيحة.");
            return View(vm);
        }

        AccountLockout.Reset(user);
        await _db.SaveChangesAsync();
        await SignInAsync(user, vm.RememberMe);

        return !string.IsNullOrEmpty(vm.ReturnUrl) && Url.IsLocalUrl(vm.ReturnUrl)
            ? LocalRedirect(vm.ReturnUrl) : RedirectToAction("Index", "Home");
    }

    [HttpPost]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction("Index", "Home");
    }

    [HttpGet]
    public async Task<IActionResult> Profile() => View(await _profiles.GetAsync(User.GetUserId()));

    [HttpPost]
    public async Task<IActionResult> UpdatePhoto(IFormFile? photo, bool remove = false)
    {
        var uid = User.GetUserId();
        var user = await _db.Users.FirstAsync(u => u.Id == uid);
        var oldPath = user.ImagePath;

        if (remove)
        {
            user.ImagePath = null;
        }
        else if (photo is { Length: > 0 })
        {
            var saved = await SaveProfileImageAsync(photo);
            if (saved.Error is not null)
            {
                TempData["Error"] = saved.Error;
                return RedirectToAction(nameof(Profile));
            }
            user.ImagePath = saved.Url;
        }
        else
        {
            TempData["Error"] = "اختر صورة أولاً.";
            return RedirectToAction(nameof(Profile));
        }

        await _db.SaveChangesAsync();
        _images.Delete(oldPath, _uploads.Root);

        var auth = await HttpContext.AuthenticateAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        await SignInAsync(user, auth.Properties?.IsPersistent ?? false);

        TempData["Success"] = remove ? "تم حذف صورتك الشخصية." : "تم تحديث صورتك الشخصية.";
        return RedirectToAction(nameof(Profile));
    }

    [HttpPost]
    public async Task<IActionResult> ExportData() =>
        File(await _profiles.ExportAsync(User.GetUserId()), "application/json", "unifind-my-data.json");

    [HttpPost]
    public async Task<IActionResult> DeleteAccount()
    {
        if (User.IsInRole(AppRoles.Admin))
        {
            TempData["Error"] = "لا يمكن حذف حساب المشرف من هنا.";
            return RedirectToAction(nameof(Profile));
        }
        var uid = User.GetUserId();
        // مشرف سابق تم تنزيل صلاحيته: سجل التدقيق مرتبط بحسابه ولا يُحذف
        if (await _db.AuditLogs.AnyAsync(a => a.AdminUserId == uid))
        {
            TempData["Error"] = "لا يمكن حذف حساب مرتبط بسجل التدقيق.";
            return RedirectToAction(nameof(Profile));
        }
        await _profiles.DeleteAsync(uid);

        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction("Index", "Home");
    }

    private async Task<(string? Url, string? Error)> SaveProfileImageAsync(IFormFile file)
    {
        try
        {
            await using var stream = file.OpenReadStream();
            var fileName = await _images.SaveAsync(stream, _uploads.Root);
            return (_uploads.PublicUrl(fileName), null);
        }
        catch (InvalidDataException ex) { return (null, ex.Message); }
    }

    private Task SignInAsync(User user, bool persistent)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.FullName),
            new(ClaimTypes.Email, user.UniversityEmail),
            new(ClaimTypes.Role, user.Role),
            new("img", user.ImagePath ?? ""),
            new(SessionStamp.ClaimType, SessionStamp.Of(user.PasswordHash))
        };
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
        return HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal,
            new AuthenticationProperties { IsPersistent = persistent });
    }
}
