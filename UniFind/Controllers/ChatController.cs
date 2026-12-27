using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using UniFind.Models.Enums;
using UniFind.Data;
using UniFind.Services;
using UniFind.Hubs;
using UniFind.ViewModels;

namespace UniFind.Controllers;

public class ChatController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly IHubContext<ChatHub> _hub;
    private readonly IOnlinePresence _presence;

    public ChatController(ApplicationDbContext db, IHubContext<ChatHub> hub, IOnlinePresence presence)
    {
        _db = db; _hub = hub; _presence = presence;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var uid = User.GetUserId();
        var rows = await LoadThreadsAsync(uid);
        return View(rows);
    }

    private async Task<List<ChatListItemVm>> LoadThreadsAsync(int uid)
    {
        var rows = await _db.ChatThreads.AsNoTracking()
            .Where(t => t.IsUnlocked && (t.OwnerId == uid || t.FinderId == uid))
            .Select(t => new ChatListItemVm
            {
                ThreadId = t.Id,
                PeerId = t.OwnerId == uid ? t.FinderId : t.OwnerId,
                PeerName = t.OwnerId == uid ? t.Finder.FullName : t.Owner.FullName,
                PeerImage = t.OwnerId == uid ? t.Finder.ImagePath : t.Owner.ImagePath,
                ItemTitle = t.MatchSuggestion.FoundReport.Title,
                IsClosed = t.ClosedAt != null,
                LastMessage = _db.ChatMessages.Where(m => m.ThreadId == t.Id).OrderByDescending(m => m.SentAt).Select(m => m.Body).FirstOrDefault(),
                LastAt = _db.ChatMessages.Where(m => m.ThreadId == t.Id).OrderByDescending(m => m.SentAt).Select(m => (DateTime?)m.SentAt).FirstOrDefault() ?? t.CreatedAt,
                Unread = _db.ChatMessages.Count(m => m.ThreadId == t.Id && m.ReadAt == null && m.SenderId != uid)
            }).ToListAsync();

        var statuses = await _presence.AreOnlineAsync(rows.Select(r => r.PeerId).Distinct().ToArray());
        var map = rows.Select(r => r.PeerId).Distinct().Zip(statuses).ToDictionary(x => x.First, x => x.Second);
        rows.ForEach(r => r.IsOnline = map.TryGetValue(r.PeerId, out var online) && online);
        return rows.OrderByDescending(r => r.LastAt).ToList();
    }

    [HttpGet]
    public async Task<IActionResult> Thread(Guid id)
    {
        var uid = User.GetUserId();
        var t = await _db.ChatThreads
            .Include(x => x.Owner).Include(x => x.Finder)
            .Include(x => x.MatchSuggestion).ThenInclude(m => m.FoundReport).ThenInclude(r => r.CampusLocation)
            .AccessibleTo(uid)
            .FirstOrDefaultAsync(x => x.Id == id);
        if (t is null) return NotFound();

        var messages = await _db.ChatMessages.Where(m => m.ThreadId == id).OrderBy(m => m.SentAt).ToListAsync();

        var unread = messages.Where(m => m.SenderId != uid && m.ReadAt == null).ToList();
        if (unread.Count > 0)
        {
            var now = DateTime.UtcNow;
            unread.ForEach(m => { m.ReadAt = now; m.DeliveredAt ??= now; });
            await _db.SaveChangesAsync();
            await _hub.Clients.Group(ChatHub.GroupName(id))
                .SendAsync("MessageStatus", unread.Select(m => m.MessageId).ToList(), "read");
        }

        var peer = t.OwnerId == uid ? t.Finder : t.Owner;
        var found = t.MatchSuggestion.FoundReport;
        return View(new ChatThreadViewModel
        {
            Threads = await LoadThreadsAsync(uid),
            ThreadId = t.Id,
            CurrentUserId = uid,
            PeerDisplayName = peer.FullName,
            IsPeerOnline = await _presence.IsOnlineAsync(peer.Id),
            ItemContext = new ItemSummaryVm
            {
                Title = found.Title, ReferenceCode = found.ReferenceCode,
                LocationName = found.CampusLocation.NameAr, ImagePath = found.ImagePath
            },
            Messages = messages.Select(m => new ChatMessageVm
            {
                MessageId = m.MessageId, IsMine = m.SenderId == uid, Body = m.Body,
                SentAt = m.SentAt, IsRead = m.ReadAt != null, IsDelivered = m.DeliveredAt != null
            }).ToList(),
            PeerImagePath = peer.ImagePath,
            MeetingSpots = new[] { found.CampusLocation.NameAr, "المكتبة المركزية", "مكتب الأمن الجامعي", "الكافتيريا", "الساحة الرئيسية" }.Distinct().ToList(),
            IsClosed = t.ClosedAt != null,
            CanMarkReturned = t.ClosedAt == null && t.OwnerId == uid
        });
    }

    [HttpPost]
    public async Task<IActionResult> MarkReturned(Guid id)
    {
        var uid = User.GetUserId();
        var t = await _db.ChatThreads
            .Include(x => x.MatchSuggestion).ThenInclude(m => m.LostReport)
            .Include(x => x.MatchSuggestion).ThenInclude(m => m.FoundReport)
            .FirstOrDefaultAsync(x => x.Id == id && x.OwnerId == uid && x.ClosedAt == null);
        if (t is null) return NotFound();

        await using var tx = await _db.Database.BeginTransactionAsync();
        var now = DateTime.UtcNow;
        t.ClosedAt = now;
        t.MatchSuggestion.LostReport.Status = ReportStatus.Returned;
        t.MatchSuggestion.LostReport.ReturnedAt = now;
        t.MatchSuggestion.FoundReport.Status = ReportStatus.Returned;
        t.MatchSuggestion.FoundReport.ReturnedAt = now;
        await _db.SaveChangesAsync();
        await tx.CommitAsync();

        await _hub.Clients.Group(ChatHub.GroupName(id)).SendAsync("ThreadClosed");
        return RedirectToAction(nameof(Thread), new { id });
    }
}
