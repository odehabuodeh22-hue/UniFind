using System.ComponentModel.DataAnnotations;

namespace UniFind.ViewModels;

public class MatchesVerifyViewModel
{
    public int MatchId { get; set; }
    public string ReferenceCode { get; set; } = "";
    public int ScorePercentage { get; set; }
    public ItemSummaryVm MatchedItem { get; set; } = new();
    public List<string> MatchReasons { get; set; } = new();
    public string SecretQuestion { get; set; } = "";

    [Required(ErrorMessage = "اكتب إجابتك")]
    public string SubmittedAnswer { get; set; } = "";

    public int RemainingAttempts { get; set; }
    public bool IsLocked { get; set; }
    public int LockedMinutes { get; set; }
}

public class MatchListItemVm
{
    public int MatchId { get; set; }
    public int Score { get; set; }
    public string Title { get; set; } = "";
    public string LocationName { get; set; } = "";
    public string ReferenceCode { get; set; } = "";
    public bool IsOwner { get; set; }
    public Guid? ThreadId { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class MatchesIndexViewModel { public List<MatchListItemVm> Items { get; set; } = new(); }
