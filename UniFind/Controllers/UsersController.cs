using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using UniFind.Data;
using UniFind.Models;
using UniFind.Models.Entities;
using UniFind.Services;
using UniFind.ViewModels;

namespace UniFind.Controllers;

[Authorize(Roles = AppRoles.Admin)]
public class UsersController : Controller
{

    private readonly ApplicationDbContext _db;
    private readonly ImageStorage _images;
    private readonly UploadStoragePaths _uploads;
    
    public UsersController(ApplicationDbContext db, ImageStorage images, UploadStoragePaths uploads)
    { _db = db; _images = images; _uploads = uploads; }

    public async Task<IActionResult> Index()
    {
        var users = await _db.Users.AsNoTracking().OrderBy(u => u.Id)
            .Select(u => new UserRowVm
            {
                Id = u.Id, FullName = u.FullName, UniversityEmail = u.UniversityEmail,
                CollegeName = u.CollegeName, Role = u.Role, ImagePath = u.ImagePath, CreatedAt = u.CreatedAt,
                ReportsCount = _db.ItemReports.Count(r => r.ReporterId == u.Id)
            }).ToListAsync();
        ViewBag.Categories = await _db.Categories.AsNoTracking().OrderBy(c => c.DisplayOrder)
            .Select(c => new CategoryRowVm { Id = c.Id, NameAr = c.NameAr, ReportsCount = _db.ItemReports.Count(r => r.CategoryId == c.Id) })
            .ToListAsync();
        return View(users);
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var u = await _db.Users.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (u is null) return NotFound();
        ViewBag.Roles = AppRoles.All; ViewBag.Colleges = Colleges.Names;
        return View(new UsersEditViewModel
        {
            Id = u.Id, FullName = u.FullName, CollegeName = u.CollegeName,
            Role = u.Role, UniversityEmail = u.UniversityEmail, ImagePath = u.ImagePath
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(UsersEditViewModel vm)
    {
        var u = await _db.Users.FirstOrDefaultAsync(x => x.Id == vm.Id);
        if (u is null) return NotFound();

        var current = u.CollegeName;
        if (vm.CollegeName != current && !Colleges.Names.Contains(vm.CollegeName))
            ModelState.AddModelError(nameof(vm.CollegeName), "اختر الكلية من القائمة");
        if (!AppRoles.All.Contains(vm.Role)) ModelState.AddModelError(nameof(vm.Role), "دور غير صالح");
        if (u.Id == User.GetUserId() && vm.Role != AppRoles.Admin)
            ModelState.AddModelError(nameof(vm.Role), "لا يمكنك إزالة صلاحية المشرف عن نفسك");

        if (!ModelState.IsValid)
        {
            vm.UniversityEmail = u.UniversityEmail; vm.ImagePath = u.ImagePath;
            ViewBag.Roles = AppRoles.All; ViewBag.Colleges = Colleges.Names;
            return View(vm);
        }

        u.FullName = vm.FullName.Trim();
        u.CollegeName = vm.CollegeName.Trim();
        u.Role = vm.Role;
        _db.AuditLogs.Add(new AuditLog
        {
            AdminUserId = User.GetUserId(), Action = "User.Edit", TargetEntity = nameof(User),
            TargetId = u.Id.ToString(), Details = $"{u.UniversityEmail} → {u.Role}"
        });
        await _db.SaveChangesAsync();

        TempData["Success"] = "تم تحديث بيانات المستخدم. (التغيير على الدور يسري خلال دقيقة)";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Delete(int id)
    {
        var u = await _db.Users.AsNoTracking().Where(x => x.Id == id)
            .Select(x => new UserRowVm
            {
                Id = x.Id, FullName = x.FullName, UniversityEmail = x.UniversityEmail, CollegeName = x.CollegeName,
                Role = x.Role, ImagePath = x.ImagePath, CreatedAt = x.CreatedAt,
                ReportsCount = _db.ItemReports.Count(r => r.ReporterId == x.Id)
            }).FirstOrDefaultAsync();
        return u is null ? NotFound() : View(u);
    }

    [HttpPost, ActionName("Delete"), ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        if (id == User.GetUserId())
        {
            TempData["Error"] = "لا يمكنك حذف حسابك من هنا.";
            return RedirectToAction(nameof(Index));
        }
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == id);
        if (user is null) return NotFound();
        if (await _db.AuditLogs.AnyAsync(a => a.AdminUserId == id))
        {
            TempData["Error"] = "لا يمكن حذف مشرف لديه سجل تدقيق. غيّر دوره إلى User بدل الحذف.";
            return RedirectToAction(nameof(Index));
        }

        var reports = await _db.ItemReports.Where(r => r.ReporterId == id).Select(r => new { r.Id, r.ImagePath }).ToListAsync();
        await using var tx = await _db.Database.BeginTransactionAsync();
        await ReportCleanup.RemoveReportsAsync(_db, reports.Select(r => r.Id).ToList(), id);
        _db.Users.Remove(user);
        _db.AuditLogs.Add(new AuditLog
        {
            AdminUserId = User.GetUserId(), Action = "User.Delete", TargetEntity = nameof(User),
            TargetId = id.ToString(), Details = user.UniversityEmail
        });
        await _db.SaveChangesAsync();
        await tx.CommitAsync();

        reports.ForEach(r => _images.Delete(r.ImagePath, _uploads.Root));
        _images.Delete(user.ImagePath, _uploads.Root);

        TempData["Success"] = "تم حذف المستخدم وكل بياناته.";
        return RedirectToAction(nameof(Index));
    }
}
