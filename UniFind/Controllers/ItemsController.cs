using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using UniFind.Data;
using UniFind.Models.Entities;
using UniFind.Models.Enums;
using UniFind.Services;
using UniFind.ViewModels;
using UniFind.Models;

namespace UniFind.Controllers;

public class ItemsController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly ISecretHasher _hasher;
    private readonly ImageStorage _images;
    private readonly UploadStoragePaths _uploads;
    private readonly MatchSuggestionService _matcher;
    
    public ItemsController(ApplicationDbContext db, ISecretHasher hasher, ImageStorage images, UploadStoragePaths uploads,
                           MatchSuggestionService matcher)
    {
        _db = db; _hasher = hasher; _images = images; _uploads = uploads; _matcher = matcher;
    }

    private string UploadFolder => _uploads.Root;
    private bool IsAdmin => User.IsInRole(AppRoles.Admin);

    public async Task<IActionResult> Index()
    {
        var uid = User.GetUserId();
        var query = _db.ItemReports.AsNoTracking().NotHidden();
        if (!IsAdmin) query = query.Where(r => r.ReporterId == uid);

        var items = await query.OrderByDescending(r => r.CreatedAt)
            .Select(RowExpr).ToListAsync();
        return View(new ItemsIndexViewModel { IsAdminView = IsAdmin, Items = items });
    }

    private static System.Linq.Expressions.Expression<Func<ItemReport, ItemRowVm>> RowExpr => r => new ItemRowVm
    {
        Id = r.Id, ReferenceCode = r.ReferenceCode, Title = r.Title, Type = r.Type, Status = r.Status,
        CategoryName = r.Category.NameAr, LocationName = r.CampusLocation.NameAr,
        ReporterName = r.Reporter.FullName, ImagePath = r.ImagePath, CreatedAt = r.CreatedAt
    };

    public async Task<IActionResult> Details(int id)
    {
        var uid = User.GetUserId();
        var r = await _db.ItemReports.AsNoTracking().NotHidden().Where(x => x.Id == id)
            .Select(x => new { Row = new ItemRowVm
            {
                Id = x.Id, ReferenceCode = x.ReferenceCode, Title = x.Title, Type = x.Type, Status = x.Status,
                CategoryName = x.Category.NameAr, LocationName = x.CampusLocation.NameAr,
                Description = x.Description, ReporterName = x.Reporter.FullName, ImagePath = x.ImagePath, CreatedAt = x.CreatedAt
            }, x.ReporterId, Protected = x.VerificationChallenge != null }).FirstOrDefaultAsync();
        if (r is null) return NotFound();

        if (r.Row.Type == ReportType.Found && r.ReporterId != uid && !IsAdmin)
            r.Row.ImagePath = null; // Keep identifying details private until ownership is verified.

        return View(new ItemsDetailsViewModel
        {
            Item = r.Row, IsProtected = r.Protected,
            IsMine = r.ReporterId == uid, CanManage = r.ReporterId == uid || IsAdmin
        });
    }

    [HttpGet]
    public async Task<IActionResult> Create(ReportType? type, int? locationId)
    {
        var vm = new ItemsCreateViewModel { Type = type ?? ReportType.Found, CampusLocationId = locationId ?? 0 };
        await FillListsAsync(vm);
        return View(vm);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(ItemsCreateViewModel vm)
    {
        ValidateFoundSecret(vm);
        await ValidateLookupsAsync(vm.CategoryId, vm.CampusLocationId);

        string? imagePath = null;
        if (ModelState.IsValid && vm.Photo is { Length: > 0 })
            imagePath = await TrySaveImageAsync(vm.Photo, nameof(vm.Photo));

        if (!ModelState.IsValid)
        {
            await FillListsAsync(vm);
            return View(vm);
        }

        var report = await BuildReportAsync(vm, imagePath);
        await _db.ItemReports.AddAsync(report);
        await _db.SaveChangesAsync();

        var best = await _matcher.GenerateAsync(report.Id);
        if (vm.Type == ReportType.Lost && best is not null)
        {
            TempData["Success"] = "أبشر، لقينا تطابق محتمل لغرضك!";
            return RedirectToAction("Verify", "Matches", new { id = best.Id });
        }

        TempData["Success"] = "تم نشر البلاغ وتشغيل الرادار. سنخبرك عند ظهور تطابق.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var report = await FindManageableAsync(id);
        if (report is null) return NotFound();

        var vm = new ItemsEditViewModel
        {
            Id = report.Id, Type = report.Type, ReferenceCode = report.ReferenceCode,
            Title = report.Title, CategoryId = report.CategoryId, CampusLocationId = report.CampusLocationId,
            CurrentImagePath = report.ImagePath
        };
        await FillListsAsync(vm);
        return View(vm);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(ItemsEditViewModel vm)
    {
        var report = await FindManageableAsync(vm.Id);
        if (report is null) return NotFound();

        await ValidateLookupsAsync(vm.CategoryId, vm.CampusLocationId);

        string? newImage = null;
        if (ModelState.IsValid && vm.Photo is { Length: > 0 })
            newImage = await TrySaveImageAsync(vm.Photo, nameof(vm.Photo));

        if (!ModelState.IsValid)
        {
            vm.Type = report.Type; vm.ReferenceCode = report.ReferenceCode; vm.CurrentImagePath = report.ImagePath;
            await FillListsAsync(vm);
            return View(vm);
        }

        report.Title = vm.Title.Trim();
        report.CategoryId = vm.CategoryId;
        report.CampusLocationId = vm.CampusLocationId;
        if (newImage is not null) { _images.Delete(report.ImagePath, _uploads.Root); report.ImagePath = newImage; }
        else if (vm.RemovePhoto) { _images.Delete(report.ImagePath, _uploads.Root); report.ImagePath = null; }

        await _db.SaveChangesAsync();
        TempData["Success"] = "تم تحديث البلاغ.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Delete(int id)
    {
        var uid = User.GetUserId();
        var r = await _db.ItemReports.AsNoTracking()
            .ManageableBy(uid, IsAdmin)
            .Where(x => x.Id == id && x.Status != ReportStatus.Returned)
            .Select(RowExpr).FirstOrDefaultAsync();
        return r is null ? NotFound() : View(r);
    }

    [HttpPost, ActionName("Delete"), ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        var report = await FindManageableAsync(id);
        if (report is null) return NotFound();

        var imagePath = report.ImagePath;
        await using var tx = await _db.Database.BeginTransactionAsync();
        await ReportCleanup.RemoveReportsAsync(_db, new[] { id });
        await tx.CommitAsync();
        _images.Delete(imagePath, _uploads.Root);

        TempData["Success"] = "تم حذف البلاغ.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken, EnableRateLimiting("user-action")]
    public async Task<IActionResult> Flag(int id)
    {
        var r = await _db.ItemReports.FirstOrDefaultAsync(x => x.Id == id);
        if (r is null || r.ReporterId == User.GetUserId()) return NotFound();
        r.FlagReason ??= "تم التبليغ من مستخدم";
        await _db.SaveChangesAsync();
        TempData["Success"] = "شكراً، تم إرسال البلاغ للمراجعة.";
        return RedirectToAction("Index", "Home");
    }

    private void ValidateFoundSecret(ItemsCreateViewModel vm)
    {
        if (vm.Type != ReportType.Found) return;
        if (string.IsNullOrWhiteSpace(vm.SecretQuestion))
            ModelState.AddModelError(nameof(vm.SecretQuestion), "اكتب سؤال التحقق السري");
        if (string.IsNullOrWhiteSpace(vm.SecretAnswer))
            ModelState.AddModelError(nameof(vm.SecretAnswer), "اكتب الإجابة الصحيحة");
    }

    private async Task<ItemReport> BuildReportAsync(ItemsCreateViewModel vm, string? imagePath)
    {
        var report = new ItemReport
        {
            ReferenceCode = await ReferenceCodes.NextAsync(_db),
            Type = vm.Type,
            Title = vm.Title.Trim(),
            CategoryId = vm.CategoryId,
            CampusLocationId = vm.CampusLocationId,
            ImagePath = imagePath,
            ReporterId = User.GetUserId()
        };
        if (vm.Type == ReportType.Found)
        {
            report.VerificationChallenge = new VerificationChallenge
            {
                QuestionText = vm.SecretQuestion!.Trim(),
                AnswerHash = _hasher.Hash(AnswerNormalizer.Normalize(vm.SecretAnswer))
            };
        }
        return report;
    }

    private async Task<ItemReport?> FindManageableAsync(int id)
    {
        var uid = User.GetUserId();
        return await _db.ItemReports.ManageableBy(uid, IsAdmin)
            .FirstOrDefaultAsync(r => r.Id == id && r.Status != ReportStatus.Returned);
    }

    private async Task ValidateLookupsAsync(int categoryId, int locationId)
    {
        if (categoryId > 0 && !await _db.Categories.AnyAsync(c => c.Id == categoryId && c.IsActive))
            ModelState.AddModelError("CategoryId", "الفئة غير صالحة");
        if (locationId > 0 && !await _db.CampusLocations.AnyAsync(l => l.Id == locationId))
            ModelState.AddModelError("CampusLocationId", "الموقع غير صالح");
    }

    private async Task<string?> TrySaveImageAsync(IFormFile file, string field)
    {
        try
        {
            await using var stream = file.OpenReadStream();
            return _uploads.PublicUrl(await _images.SaveAsync(stream, UploadFolder));
        }
        catch (InvalidDataException ex)
        {
            ModelState.AddModelError(field, ex.Message);
            return null;
        }
    }

    private async Task<(List<OptionVm> Categories, List<OptionVm> Locations)> LoadListsAsync()
    {
        var cats = await _db.Categories.AsNoTracking().Where(c => c.IsActive).OrderBy(c => c.DisplayOrder)
            .Select(c => new OptionVm { Id = c.Id, Name = c.NameAr }).ToListAsync();
        var locs = await _db.CampusLocations.AsNoTracking().OrderBy(l => l.DisplayOrder)
            .Select(l => new OptionVm { Id = l.Id, Name = l.NameAr }).ToListAsync();
        return (cats, locs);
    }

    private async Task FillListsAsync(ItemsCreateViewModel vm) => (vm.Categories, vm.Locations) = await LoadListsAsync();
    private async Task FillListsAsync(ItemsEditViewModel vm) => (vm.Categories, vm.Locations) = await LoadListsAsync();
}
