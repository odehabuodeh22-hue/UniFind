using UniFind.Models.Enums;

namespace UniFind.ViewModels;

public class SmartMatchBannerVm
{
    public int MatchId { get; set; }
    public int Score { get; set; }
    public string Title { get; set; } = "";
    public string LocationName { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}

public class HomeIndexViewModel
{
    public string? SearchQuery { get; set; }
    public ReportType? ActiveTab { get; set; }
    public int? SelectedBuildingId { get; set; }
    public SmartMatchBannerVm? TopMatchAlert { get; set; }
    public PagedList<ItemCardVm> Items { get; set; } = new(new List<ItemCardVm>(), 1, 6, 0);
    public List<OptionVm> Buildings { get; set; } = new();
    public int CountAll { get; set; }
    public int CountLost { get; set; }
    public int CountFound { get; set; }
}

public class WelcomeViewModel
{
    public int TotalReports { get; set; }
    public int ReturnedCount { get; set; }
    public int UsersCount { get; set; }
}
