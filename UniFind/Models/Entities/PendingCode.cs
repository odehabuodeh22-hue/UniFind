namespace UniFind.Models.Entities;

/// <summary>رمز تحقق مؤقت. المحاولات وحدّ الإصدار محفوظة بالقاعدة ليشترك فيها كل الخوادم.</summary>
public class PendingCode
{
    public Guid Id { get; set; }
    public string Purpose { get; set; } = "";
    public string Email { get; set; } = "";
    public string CodeHash { get; set; } = "";
    public string Payload { get; set; } = "";
    public int HourBucket { get; set; }
    public int Slot { get; set; }
    public int Attempts { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? ConsumedAt { get; set; }
}
