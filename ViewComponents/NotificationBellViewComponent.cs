using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QuanLyNhaCungCapVLXD.Data;

namespace QuanLyNhaCungCapVLXD.ViewComponents;

public class NotificationBellViewComponent(AppDbContext db) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync()
    {
        if (!int.TryParse(HttpContext.User.FindFirst("UserId")?.Value, out var userId)) return View(0);
        await SupplierDocumentReminders.RefreshAsync(db, userId);
        if (HttpContext.User.IsInRole("Nhân viên")) await ConsultationNotifications.RefreshAsync(db, userId);
        var unread = await db.VisibleNotifications(userId, HttpContext.User.IsInRole("Admin")).CountAsync(x => x.ReadAt == null);
        return View(unread);
    }
}
