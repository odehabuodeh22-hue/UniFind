using System.Globalization;

namespace UniFind.Services;

public static class ArabicFormat
{
    private static readonly CultureInfo Ar = CultureInfo.GetCultureInfo("ar-JO");
    private static readonly TimeZoneInfo Amman = FindAmman();

    private static TimeZoneInfo FindAmman()
    {
        foreach (var id in new[] { "Asia/Amman", "Jordan Standard Time" })
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
            catch (TimeZoneNotFoundException) {  }
            catch (InvalidTimeZoneException) {  }
        }
        return TimeZoneInfo.Local;
    }

    public static DateTime ToLocal(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Amman);

    public static string Clock(DateTime utc) => ToLocal(utc).ToString("hh:mm tt", Ar);

    public static string TimeAgo(DateTime utc)
    {
        var d = DateTime.UtcNow - utc;
        if (d.TotalMinutes < 1) return "الآن";
        if (d.TotalMinutes < 60) return $"قبل {(int)d.TotalMinutes} د";
        if (d.TotalHours < 24)
        {
            var h = (int)d.TotalHours;
            return h == 1 ? "قبل ساعة" : h == 2 ? "منذ ساعتين" : $"قبل {h} ساعات";
        }
        var days = (int)d.TotalDays;
        return days == 1 ? "أمس" : $"قبل {days} أيام";
    }
}
