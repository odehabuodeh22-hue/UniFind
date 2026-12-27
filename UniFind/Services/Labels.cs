using UniFind.Models.Enums;

namespace UniFind.Services;

public static class Labels
{
    public static string Type(ReportType t) => t == ReportType.Lost ? "مفقود" : "موجود";
    public static string TypeBadge(ReportType t) => t == ReportType.Lost ? "text-bg-danger" : "text-bg-primary";

    public static string Status(ReportStatus s) => s switch
    {
        ReportStatus.Active => "نشط",
        ReportStatus.Matched => "تطابق ذكي",
        ReportStatus.Verified => "تم التحقق",
        ReportStatus.Returned => "تم التسليم",
        _ => "مخفي"
    };

    public static string StatusBadge(ReportStatus s) => s switch
    {
        ReportStatus.Active => "text-bg-secondary",
        ReportStatus.Matched => "text-bg-warning",
        ReportStatus.Verified => "text-bg-info",
        ReportStatus.Returned => "text-bg-success",
        _ => "text-bg-dark"
    };
}
