using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using UniFind.Data;
using UniFind.Services;

namespace UniFind.ViewComponents;

public class UnreadChatsViewComponent : ViewComponent
{
    private readonly ApplicationDbContext _db;
    public UnreadChatsViewComponent(ApplicationDbContext db) => _db = db;

    public async Task<IViewComponentResult> InvokeAsync()
    {
        if (HttpContext.User.Identity?.IsAuthenticated != true) return Content("");
        var uid = HttpContext.User.GetUserId();
        var n = await _db.ChatMessages.CountAsync(m => m.ReadAt == null && m.SenderId != uid
                                                       && (m.Thread.OwnerId == uid || m.Thread.FinderId == uid));
        return Content(n == 0 ? "" : n.ToString());
    }
}
