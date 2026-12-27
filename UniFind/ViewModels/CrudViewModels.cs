using System.ComponentModel.DataAnnotations;
using UniFind.Models.Enums;
using UniFind.Models;

namespace UniFind.ViewModels;

public class ItemRowVm
{
    public int Id { get; set; }
    public string ReferenceCode { get; set; } = "";
    public string Title { get; set; } = "";
    public ReportType Type { get; set; }
    public ReportStatus Status { get; set; }
    public string? Description { get; set; }
    public string CategoryName { get; set; } = "";
    public string LocationName { get; set; } = "";
    public string ReporterName { get; set; } = "";
    public string? ImagePath { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class ItemsIndexViewModel
{
    public bool IsAdminView { get; set; }
    public List<ItemRowVm> Items { get; set; } = new();
}

public class ItemsEditViewModel
{
    public int Id { get; set; }
    public ReportType Type { get; set; }
    public string ReferenceCode { get; set; } = "";
    public string? CurrentImagePath { get; set; }

    [Required(ErrorMessage = "اكتب اسم الغرض"), MaxLength(120)]
    public string Title { get; set; } = "";

    [Range(1, int.MaxValue, ErrorMessage = "اختر الفئة")]
    public int CategoryId { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "اختر الموقع داخل الجامعة")]
    public int CampusLocationId { get; set; }

    public IFormFile? Photo { get; set; }
    public bool RemovePhoto { get; set; }

    public List<OptionVm> Categories { get; set; } = new();
    public List<OptionVm> Locations { get; set; } = new();
}

public class ItemsDetailsViewModel
{
    public ItemRowVm Item { get; set; } = new();
    public bool IsProtected { get; set; }
    public bool IsMine { get; set; }
    public bool CanManage { get; set; }
}

public class UserRowVm
{
    public int Id { get; set; }
    public string FullName { get; set; } = "";
    public string UniversityEmail { get; set; } = "";
    public string CollegeName { get; set; } = "";
    public string Role { get; set; } = "";
    public string? ImagePath { get; set; }
    public int ReportsCount { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class UsersEditViewModel
{
    public int Id { get; set; }
    public string UniversityEmail { get; set; } = "";
    public string? ImagePath { get; set; }

    [Required(ErrorMessage = "الاسم مطلوب"), MaxLength(100)]
    public string FullName { get; set; } = "";

    [Required(ErrorMessage = "الكلية مطلوبة"), MaxLength(100)]
    public string CollegeName { get; set; } = "";

    [Required]
    public string Role { get; set; } = AppRoles.User;
}

public class CategoryRowVm
{
    public int Id { get; set; }
    public string NameAr { get; set; } = "";
    public string? NameEn { get; set; }
    public bool IsActive { get; set; }
    public int DisplayOrder { get; set; }
    public int ReportsCount { get; set; }
}

public class CategoriesEditViewModel
{
    public int Id { get; set; }

    [Required(ErrorMessage = "اسم الفئة بالعربية مطلوب"), MaxLength(60)]
    public string NameAr { get; set; } = "";

    [MaxLength(60)]
    public string? NameEn { get; set; }

    public bool IsActive { get; set; } = true;

    [Range(0, 999, ErrorMessage = "رقم الترتيب بين 0 و 999")]
    public int DisplayOrder { get; set; }
}
