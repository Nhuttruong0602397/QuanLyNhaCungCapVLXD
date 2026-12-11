using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QuanLyNhaCungCapVLXD.Data;

namespace QuanLyNhaCungCapVLXD.ViewComponents;

public class NotificationBellViewComponent(AppDbContext db) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync()
    {
        if (!int.TryParse(HttpContext.User.FindFirst("UserId")?.Value, out var userId)) return View(0);
        var unread = await db.SystemNotifications.CountAsync(x => x.UserId == userId && x.ReadAt == null);
        return View(unread);
    }
}
