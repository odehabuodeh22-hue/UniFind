namespace UniFind.Models.Entities;

public class MatchSuggestion
{
    public int Id { get; set; }
    public int LostReportId { get; set; }
    public ItemReport LostReport { get; set; } = null!;
    public int FoundReportId { get; set; }
    public ItemReport FoundReport { get; set; } = null!;
    public int Score { get; set; }
    public string ReasonsJson { get; set; } = "[]";
    public bool IsDismissed { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
