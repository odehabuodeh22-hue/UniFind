using System.ComponentModel.DataAnnotations;

namespace UniFind.ViewModels;

public class AdminKpiVm
{
    public int TotalReports { get; set; }
    public int NewThisWeek { get; set; }
    public int ReturnRatePercent { get; set; }
    public int ReturnedCount { get; set; }
    public double AvgReturnHours { get; set; }
    public int PendingReview { get; set; }
}
public class CampusHotspotVm { public string Name { get; set; } = ""; public int Percent { get; set; } }
public class CategoryStatsVm { public int Id { get; set; } public string Name { get; set; } = ""; public int Count { get; set; } }
public class ModerationQueueItemVm
{
    public int Id { get; set; }
    public string ReferenceCode { get; set; } = "";
    public string Title { get; set; } = "";
    public string Reason { get; set; } = "";
    public bool HasImage { get; set; }
}
public class AuditLogVm
{
    public DateTime Timestamp { get; set; }
    public string AdminName { get; set; } = "";
    public string Action { get; set; } = "";
    public string Target { get; set; } = "";
}
public class AdminDashboardViewModel
{
    public string AdminName { get; set; } = "";
    public string AdminCollege { get; set; } = "";
    public AdminKpiVm Metrics { get; set; } = new();
    public List<CampusHotspotVm> Hotspots { get; set; } = new();
    public List<CategoryStatsVm> Categories { get; set; } = new();
    public List<ModerationQueueItemVm> FlaggedReports { get; set; } = new();
    public List<AuditLogVm> RecentAudit { get; set; } = new();
}
