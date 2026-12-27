using UniFind.Models.Enums;

namespace UniFind.Models.Entities;

public class ItemReport
{
    public int Id { get; set; }
    public string ReferenceCode { get; set; } = "";
    public ReportType Type { get; set; }
    public ReportStatus Status { get; set; } = ReportStatus.Active;
    public string Title { get; set; } = "";
    public string? Description { get; set; }

    public int CategoryId { get; set; }
    public Category Category { get; set; } = null!;

    public int CampusLocationId { get; set; }
    public CampusLocation CampusLocation { get; set; } = null!;

    public string? ImagePath { get; set; }

    public int ReporterId { get; set; }
    public User Reporter { get; set; } = null!;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ReturnedAt { get; set; }

    public string? FlagReason { get; set; }

    public VerificationChallenge? VerificationChallenge { get; set; }
}
