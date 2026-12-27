namespace UniFind.Models;

public static class Colleges
{
    public sealed record College(string Name, string Icon);

    public static readonly IReadOnlyList<College> All = new List<College>
    {
        new("كلية الشريعة", "bi-moon-stars"),
        new("كلية الآداب", "bi-feather"),
        new("كلية الاقتصاد والعلوم الإدارية", "bi-graph-up-arrow"),
        new("كلية العلوم التربوية", "bi-mortarboard"),
        new("كلية الحقوق", "bi-bank"),
        new("كلية الفنون والتصميم", "bi-palette"),
        new("كلية الإعلام", "bi-broadcast"),
        new("كلية طب الأسنان", "bi-emoji-smile"),
        new("كلية الصيدلة", "bi-capsule"),
        new("كلية التمريض", "bi-heart-pulse"),
        new("كلية العلوم الطبية المساندة", "bi-activity"),
        new("كلية العلوم", "bi-eyedropper"),
        new("كلية تكنولوجيا المعلومات", "bi-cpu"),
        new("كلية الهندسة التكنولوجية", "bi-gear"),
        new("كلية الدراسات العليا", "bi-award"),
    };

    public static readonly IReadOnlyList<string> Names = All.Select(c => c.Name).ToList();

    public static readonly IReadOnlyList<string> CommonPlaces = new[]
    {
        "المكتبة المركزية", "مكتب الأمن الجامعي", "الكافتيريا", "الساحة الرئيسية", "المسجد"
    };
}
