namespace UniFind.Models.Entities;

public class VerificationChallenge
{
    public int Id { get; set; }
    public int ItemReportId { get; set; }
    public ItemReport ItemReport { get; set; } = null!;
    public string QuestionText { get; set; } = "";
    public string AnswerHash { get; set; } = "";
    public int FailedAttempts { get; set; }
    public DateTime? LockedUntil { get; set; }
}
