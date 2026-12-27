using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using UniFind.Services;
using UniFind.Models.Entities;
using UniFind.Models.Enums;
using UniFind.Data;
using UniFind.ViewModels;

namespace UniFind.Controllers;

public class MatchesController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly VerificationService _verification;

    public MatchesController(ApplicationDbContext db, VerificationService verification)
    {
        _db = db; _verification = verification;
    }

    public async Task<IActionResult> Index()
    {
        var uid = User.GetUserId();
        var items = await _db.MatchSuggestions.AsNoTracking()
            .Where(m => !m.IsDismissed && (m.LostReport.ReporterId == uid || m.FoundReport.ReporterId == uid)
                        && m.LostReport.Status != ReportStatus.Hidden && m.FoundReport.Status != ReportStatus.Hidden)
            .OrderByDescending(m => m.Score)
            .Select(m => new MatchListItemVm
            {
                MatchId = m.Id,
                Score = m.Score,
                IsOwner = m.LostReport.ReporterId == uid,
                Title = m.LostReport.ReporterId == uid ? m.FoundReport.Title : m.LostReport.Title,
                LocationName = m.LostReport.ReporterId == uid ? m.FoundReport.CampusLocation.NameAr : m.LostReport.CampusLocation.NameAr,
                ReferenceCode = m.LostReport.ReporterId == uid ? m.FoundReport.ReferenceCode : m.LostReport.ReferenceCode,
                ThreadId = _db.ChatThreads.Where(t => t.MatchSuggestionId == m.Id).Select(t => (Guid?)t.Id).FirstOrDefault(),
                CreatedAt = m.CreatedAt
            }).ToListAsync();
        return View(new MatchesIndexViewModel { Items = items });
    }

    public async Task<IActionResult> Claim(int id)
    {
        var uid = User.GetUserId();
        var matchId = await _db.MatchSuggestions
            .Where(m => m.FoundReportId == id && m.LostReport.ReporterId == uid && !m.IsDismissed)
            .OrderByDescending(m => m.Score).Select(m => (int?)m.Id).FirstOrDefaultAsync();

        if (matchId is not null) return RedirectToAction(nameof(Verify), new { id = matchId });

        TempData["Error"] = "لم نجد بلاغ مفقود لك يطابق هذا الغرض. أبلغ عن مفقودك أولاً وسنطابقه تلقائياً.";
        return RedirectToAction("Create", "Items", new { type = ReportType.Lost });
    }

    [HttpGet]
    public async Task<IActionResult> Verify(int id)
    {
        var m = await _verification.LoadAsync(id, User.GetUserId());
        if (m is null) return NotFound();

        var existing = await _db.ChatThreads.Where(t => t.MatchSuggestionId == id).Select(t => (Guid?)t.Id).FirstOrDefaultAsync();
        if (existing is not null) return RedirectToAction("Thread", "Chat", new { id = existing });

        await _verification.ResetLockIfExpiredAsync(m.FoundReport.VerificationChallenge);
        return View(BuildVm(m, ""));
    }

    [HttpPost, ValidateAntiForgeryToken, EnableRateLimiting("verify")]
    public async Task<IActionResult> Verify(int id, MatchesVerifyViewModel posted)
    {
        var m = await _verification.LoadAsync(id, User.GetUserId());
        if (m?.FoundReport.VerificationChallenge is null) return NotFound();
        if (!ModelState.IsValid) return View(BuildVm(m, posted.SubmittedAnswer));

        var result = await _verification.ClaimAsync(m, posted.SubmittedAnswer);
        switch (result.Outcome)
        {
            case ClaimOutcome.NotFound:
                return NotFound();
            case ClaimOutcome.Locked:
                ModelState.AddModelError("", "تم قفل التحقق مؤقتاً بسبب محاولات خاطئة متكررة.");
                return View(BuildVm(m, ""));
            case ClaimOutcome.WrongAnswer:
                ModelState.AddModelError("", "الإجابة غير صحيحة. حاول مرة أخرى.");
                return View(BuildVm(m, ""));
            case ClaimOutcome.Unavailable:
                TempData["Error"] = "تمت المطالبة بهذا الغرض أو لم يعد متاحاً للتحقق.";
                return RedirectToAction(nameof(Index));
            case ClaimOutcome.Unlocked:
                TempData["Success"] = "تم التحقق بنجاح! تم فتح المحادثة مع الواجد.";
                break;
        }
        return RedirectToAction("Thread", "Chat", new { id = result.ThreadId });
    }

    [HttpPost, ValidateAntiForgeryToken, EnableRateLimiting("user-action")]
    public async Task<IActionResult> Dismiss(int id)
    {
        var m = await _verification.LoadAsync(id, User.GetUserId());
        if (m is null) return NotFound();
        m.IsDismissed = true;
        await _db.SaveChangesAsync();
        return RedirectToAction("Index", "Home");
    }

    private static MatchesVerifyViewModel BuildVm(MatchSuggestion m, string answer)
    {
        var c = m.FoundReport.VerificationChallenge;
        var locked = c is not null && ClaimLockout.IsLocked(c, DateTime.UtcNow);
        return new MatchesVerifyViewModel
        {
            MatchId = m.Id,
            ReferenceCode = m.FoundReport.ReferenceCode,
            ScorePercentage = m.Score,
            MatchedItem = new ItemSummaryVm
            {
                Title = m.FoundReport.Title,
                ReferenceCode = m.FoundReport.ReferenceCode,
                LocationName = m.FoundReport.CampusLocation.NameAr,
                ImagePath = null // Do not reveal identifying photos before ownership verification.
            },
            MatchReasons = MatchSuggestionService.ParseReasons(m.ReasonsJson),
            SecretQuestion = c?.QuestionText ?? "",
            SubmittedAnswer = answer,
            RemainingAttempts = c is null ? ClaimLockout.MaxAttempts : ClaimLockout.Remaining(c),
            IsLocked = locked,
            LockedMinutes = locked ? (int)Math.Ceiling((c!.LockedUntil!.Value - DateTime.UtcNow).TotalMinutes) : 0
        };
    }
}
