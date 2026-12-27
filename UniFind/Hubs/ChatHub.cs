using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using UniFind.Models.Entities;
using UniFind.Data;
using UniFind.Services;

namespace UniFind.Hubs;

[Authorize]
public class ChatHub : Hub
{
    private readonly ApplicationDbContext _db;
    private readonly IOnlinePresence _presence;
    private readonly IChatMessageRateLimiter _messageLimiter;

    public ChatHub(ApplicationDbContext db, IOnlinePresence presence, IChatMessageRateLimiter messageLimiter)
    {
        _db = db;
        _presence = presence;
        _messageLimiter = messageLimiter;
    }

    public static string GroupName(Guid threadId) => $"thread-{threadId:N}";

    public override async Task OnConnectedAsync()
    {
        var uid = Context.User!.GetUserId();
        await _presence.ConnectedAsync(uid, Context.ConnectionId);
        await MarkPendingDeliveredAsync(uid);
        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        await _presence.DisconnectedAsync(Context.User!.GetUserId(), Context.ConnectionId);
        await base.OnDisconnectedAsync(exception);
    }

    // Clients refresh their Redis presence lease while the SignalR connection is alive.
    public Task Heartbeat() => _presence.ConnectedAsync(Context.User!.GetUserId(), Context.ConnectionId);

    public async Task JoinThread(Guid threadId)
    {
        if (await GetAuthorizedThreadAsync(threadId) is null) throw new HubException("غير مصرّح.");
        await Groups.AddToGroupAsync(Context.ConnectionId, GroupName(threadId));
    }

    // The reader has the conversation open and visible.
    public async Task MarkRead(Guid threadId)
    {
        if (await GetAuthorizedThreadAsync(threadId) is null) return;
        var uid = Context.User!.GetUserId();
        var ids = await _db.ChatMessages
            .Where(m => m.ThreadId == threadId && m.SenderId != uid && m.ReadAt == null)
            .Select(m => m.MessageId).ToListAsync();
        if (ids.Count == 0) return;

        var now = DateTime.UtcNow;
        await _db.ChatMessages.Where(m => ids.Contains(m.MessageId))
            .ExecuteUpdateAsync(s => s
                .SetProperty(m => m.ReadAt, now)
                .SetProperty(m => m.DeliveredAt, m => m.DeliveredAt ?? now));
        await Clients.Group(GroupName(threadId)).SendAsync("MessageStatus", ids, "read");
    }

    private async Task MarkPendingDeliveredAsync(int uid)
    {
        var pending = await _db.ChatMessages
            .Where(m => m.SenderId != uid && m.DeliveredAt == null && m.ReadAt == null
                        && m.Thread.IsUnlocked && (m.Thread.OwnerId == uid || m.Thread.FinderId == uid))
            .Select(m => new { m.ThreadId, m.MessageId }).ToListAsync();
        if (pending.Count == 0) return;

        var all = pending.Select(m => m.MessageId).ToList();
        var now = DateTime.UtcNow;
        await _db.ChatMessages.Where(m => all.Contains(m.MessageId))
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.DeliveredAt, now));
        foreach (var thread in pending.GroupBy(m => m.ThreadId))
            await Clients.Group(GroupName(thread.Key))
                .SendAsync("MessageStatus", thread.Select(m => m.MessageId).ToList(), "delivered");
    }

    public async Task Typing(Guid threadId)
    {
        if (await GetAuthorizedThreadAsync(threadId) is null) return;
        await Clients.OthersInGroup(GroupName(threadId)).SendAsync("PeerTyping");
    }

    public async Task SendMessage(Guid threadId, Guid messageId, string body)
    {
        body = (body ?? "").Trim();
        if (body.Length is 0 or > 1000) throw new HubException("نص الرسالة غير صالح.");

        var uid = Context.User!.GetUserId();
        if (!await _messageLimiter.TryAcquireAsync(uid))
            throw new HubException("أرسلت رسائل كثيرة خلال وقت قصير. حاول بعد قليل.");

        var thread = await GetAuthorizedThreadAsync(threadId);
        if (thread is null || thread.ClosedAt != null) throw new HubException("المحادثة غير متاحة.");

        if (await _db.ChatMessages.AnyAsync(m => m.MessageId == messageId)) return;

        var peerId = thread.OwnerId == uid ? thread.FinderId : thread.OwnerId;
        var delivered = await _presence.IsOnlineAsync(peerId);
        var msg = new ChatMessage
        {
            ThreadId = threadId, SenderId = uid, MessageId = messageId, Body = body,
            DeliveredAt = delivered ? DateTime.UtcNow : null
        };
        _db.ChatMessages.Add(msg);
        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            _db.Entry(msg).State = EntityState.Detached;
            if (await _db.ChatMessages.AsNoTracking().AnyAsync(m => m.MessageId == messageId)) return;
            throw;
        }

        await Clients.Group(GroupName(threadId)).SendAsync("ReceiveMessage", new
        {
            messageId,
            senderId = uid,
            body,
            delivered,
            time = ArabicFormat.Clock(msg.SentAt)
        });
    }

    private Task<ChatThread?> GetAuthorizedThreadAsync(Guid threadId)
    {
        var uid = Context.User!.GetUserId();
        return _db.ChatThreads.AsNoTracking()
            .AccessibleTo(uid)
            .FirstOrDefaultAsync(t => t.Id == threadId);
    }
}
