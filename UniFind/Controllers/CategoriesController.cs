using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using UniFind.Data;
using UniFind.Models.Entities;
using UniFind.Services;
using UniFind.ViewModels;
using UniFind.Models;

namespace UniFind.Controllers;

[Authorize(Roles = AppRoles.Admin)]
public class CategoriesController : Controller
{
    private readonly ApplicationDbContext _db;
    public CategoriesController(ApplicationDbContext db) => _db = db;

    public async Task<IActionResult> Index()
    {
        var list = await _db.Categories.AsNoTracking().OrderBy(c => c.DisplayOrder)
            .Select(c => new CategoryRowVm
            {
                Id = c.Id, NameAr = c.NameAr, NameEn = c.NameEn, IsActive = c.IsActive, DisplayOrder = c.DisplayOrder,
                ReportsCount = _db.ItemReports.Count(r => r.CategoryId == c.Id)
            }).ToListAsync();
        return View(list);
    }

    [HttpGet]
    public async Task<IActionResult> Create() =>
        View(new CategoriesEditViewModel { DisplayOrder = (await _db.Categories.MaxAsync(c => (int?)c.DisplayOrder) ?? 0) + 1 });

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CategoriesEditViewModel vm)
    {
        var name = vm.NameAr?.Trim() ?? "";
        if (await _db.Categories.AnyAsync(c => c.NameAr == name))
            ModelState.AddModelError(nameof(vm.NameAr), "هذه الفئة موجودة مسبقاً");
        if (!ModelState.IsValid) return View(vm);

        var cat = new Category { NameAr = name, NameEn = vm.NameEn?.Trim(), IsActive = vm.IsActive, DisplayOrder = vm.DisplayOrder };
        await _db.Categories.AddAsync(cat);
        await _db.SaveChangesAsync();
        await AuditAsync("Category.Create", cat.Id, name);

        TempData["Success"] = "تمت إضافة الفئة.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var c = await _db.Categories.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        return c is null ? NotFound() : View(new CategoriesEditViewModel
        { Id = c.Id, NameAr = c.NameAr, NameEn = c.NameEn, IsActive = c.IsActive, DisplayOrder = c.DisplayOrder });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(CategoriesEditViewModel vm)
    {
        var c = await _db.Categories.FirstOrDefaultAsync(x => x.Id == vm.Id);
        if (c is null) return NotFound();

        var name = vm.NameAr?.Trim() ?? "";
        if (await _db.Categories.AnyAsync(x => x.NameAr == name && x.Id != vm.Id))
            ModelState.AddModelError(nameof(vm.NameAr), "هذه الفئة موجودة مسبقاً");
        if (!ModelState.IsValid) return View(vm);

        c.NameAr = name; c.NameEn = vm.NameEn?.Trim(); c.IsActive = vm.IsActive; c.DisplayOrder = vm.DisplayOrder;
        await _db.SaveChangesAsync();
        await AuditAsync("Category.Edit", c.Id, name);

        TempData["Success"] = "تم تحديث الفئة.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Delete(int id)
    {
        var c = await _db.Categories.AsNoTracking().Where(x => x.Id == id)
            .Select(x => new CategoryRowVm
            {
                Id = x.Id, NameAr = x.NameAr, NameEn = x.NameEn, IsActive = x.IsActive, DisplayOrder = x.DisplayOrder,
                ReportsCount = _db.ItemReports.Count(r => r.CategoryId == x.Id)
            }).FirstOrDefaultAsync();
        return c is null ? NotFound() : View(c);
    }

    [HttpPost, ActionName("Delete"), ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        var c = await _db.Categories.FirstOrDefaultAsync(x => x.Id == id);
        if (c is null) return NotFound();

        if (await _db.ItemReports.AnyAsync(r => r.CategoryId == id))
        {
            TempData["Error"] = "لا يمكن حذف فئة مرتبطة ببلاغات. عطّلها (غير نشطة) بدل الحذف.";
            return RedirectToAction(nameof(Index));
        }
        _db.Categories.Remove(c);
        await _db.SaveChangesAsync();
        await AuditAsync("Category.Delete", id, c.NameAr);

        TempData["Success"] = "تم حذف الفئة.";
        return RedirectToAction(nameof(Index));
    }

    private async Task AuditAsync(string action, int id, string details)
    {
        _db.AuditLogs.Add(new AuditLog
        {
            AdminUserId = User.GetUserId(), Action = action, TargetEntity = nameof(Category),
            TargetId = id.ToString(), Details = details
        });
        await _db.SaveChangesAsync();
    }
}
