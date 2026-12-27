using System.ComponentModel.DataAnnotations;

namespace UniFind.ViewModels;

public class UserSignLoginViewModel
{
    [Required(ErrorMessage = "أدخل بريدك الجامعي"), EmailAddress(ErrorMessage = "صيغة البريد غير صحيحة")]
    public string UniversityEmail { get; set; } = "";

    [Required(ErrorMessage = "أدخل كلمة المرور"), DataType(DataType.Password)]
    public string Password { get; set; } = "";

    public bool RememberMe { get; set; }
    public string? ReturnUrl { get; set; }
}

public class UserSignSignUpViewModel
{
    [Required(ErrorMessage = "أدخل اسمك الكامل"), MaxLength(100)]
    public string FullName { get; set; } = "";

    [Required(ErrorMessage = "أدخل اسم الكلية"), MaxLength(100)]
    public string CollegeName { get; set; } = "";

    [Required(ErrorMessage = "أدخل بريدك الجامعي"), EmailAddress(ErrorMessage = "صيغة البريد غير صحيحة")]
    public string UniversityEmail { get; set; } = "";

    [Required(ErrorMessage = "أدخل كلمة المرور"), DataType(DataType.Password)]
    [MinLength(8, ErrorMessage = "كلمة المرور 8 أحرف على الأقل")]
    public string Password { get; set; } = "";

    [Required(ErrorMessage = "أكّد كلمة المرور"), DataType(DataType.Password)]
    [Compare(nameof(Password), ErrorMessage = "كلمتا المرور غير متطابقتين")]
    public string ConfirmPassword { get; set; } = "";
}

public class MyReportTimelineVm
{
    public int ReportId { get; set; }
    public string Title { get; set; } = "";
    public string ReferenceCode { get; set; } = "";
    public bool IsLost { get; set; }
    public int Stage { get; set; }
    public int? MatchId { get; set; }
    public int? MatchScore { get; set; }
    public Guid? ThreadId { get; set; }
}

public class UserSignProfileViewModel
{
    public string FullName { get; set; } = "";
    public string CollegeName { get; set; } = "";
    public string UniversityEmail { get; set; } = "";
    public string? ImagePath { get; set; }
    public List<MyReportTimelineVm> ActiveReports { get; set; } = new();
}
