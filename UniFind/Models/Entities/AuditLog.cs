namespace UniFind.Models.Entities;

public class AuditLog
{
    public int Id { get; set; }
    public int AdminUserId { get; set; }
    public User AdminUser { get; set; } = null!;
    public string Action { get; set; } = "";
    public string TargetEntity { get; set; } = "";
    public string TargetId { get; set; } = "";
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public string? Details { get; set; }
}
