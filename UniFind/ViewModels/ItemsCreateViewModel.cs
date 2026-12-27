using System.ComponentModel.DataAnnotations;
using UniFind.Models.Enums;

namespace UniFind.ViewModels;

public class ItemsCreateViewModel
{
    [Required] public ReportType Type { get; set; } = ReportType.Found;

    [Required(ErrorMessage = "اكتب اسم الغرض"), MaxLength(120)]
    public string Title { get; set; } = "";

    [Range(1, int.MaxValue, ErrorMessage = "اختر الفئة")]
    public int CategoryId { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "اختر الموقع داخل الجامعة")]
    public int CampusLocationId { get; set; }

    public IFormFile? Photo { get; set; }

    [MaxLength(200)] public string? SecretQuestion { get; set; }
    [MaxLength(100)] public string? SecretAnswer { get; set; }

    public List<OptionVm> Categories { get; set; } = new();
    public List<OptionVm> Locations { get; set; } = new();
}
