namespace UniFind.Models.Entities;

public class ChatThread
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int MatchSuggestionId { get; set; }
    public MatchSuggestion MatchSuggestion { get; set; } = null!;

    public int OwnerId { get; set; }
    public User Owner { get; set; } = null!;

    public int FinderId { get; set; }
    public User Finder { get; set; } = null!;

    public bool IsUnlocked { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ClosedAt { get; set; }

    public List<ChatMessage> Messages { get; set; } = new();
}
