namespace UniFind.Models.Entities;

public class ChatMessage
{
    public long Id { get; set; }
    public Guid ThreadId { get; set; }
    public ChatThread Thread { get; set; } = null!;
    public int SenderId { get; set; }
    public User Sender { get; set; } = null!;
    public Guid MessageId { get; set; }
    public string Body { get; set; } = "";
    public DateTime SentAt { get; set; } = DateTime.UtcNow;
    public DateTime? DeliveredAt { get; set; }
    public DateTime? ReadAt { get; set; }
}
