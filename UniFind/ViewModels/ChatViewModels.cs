namespace UniFind.ViewModels;

public class ChatMessageVm
{
    public Guid MessageId { get; set; }
    public bool IsMine { get; set; }
    public string Body { get; set; } = "";
    public DateTime SentAt { get; set; }
    public bool IsRead { get; set; }
    public bool IsDelivered { get; set; }
}

public class ChatThreadViewModel
{
    public List<ChatListItemVm> Threads { get; set; } = new();
    public Guid ThreadId { get; set; }
    public int CurrentUserId { get; set; }
    public string PeerDisplayName { get; set; } = "";
    public bool IsPeerOnline { get; set; }
    public ItemSummaryVm ItemContext { get; set; } = new();
    public List<ChatMessageVm> Messages { get; set; } = new();
    public bool CanMarkReturned { get; set; }
    public bool IsClosed { get; set; }
    public string? PeerImagePath { get; set; }
    public List<string> MeetingSpots { get; set; } = new();
}

public class ChatListItemVm
{
    public Guid ThreadId { get; set; }
    public int PeerId { get; set; }
    public string PeerName { get; set; } = "";
    public string? PeerImage { get; set; }
    public string ItemTitle { get; set; } = "";
    public string? LastMessage { get; set; }
    public DateTime LastAt { get; set; }
    public int Unread { get; set; }
    public bool IsClosed { get; set; }
    public bool IsOnline { get; set; }
}
