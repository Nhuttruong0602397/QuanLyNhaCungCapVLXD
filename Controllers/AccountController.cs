using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QuanLyNhaCungCapVLXD.Data;
using QuanLyNhaCungCapVLXD.Models;

namespace QuanLyNhaCungCapVLXD.Controllers;

public class AccountController(AppDbContext db, IPasswordHasher<AppUser> hasher) : Controller
{
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Users(string? q, string? status, int page = 1)
    {
        const int pageSize = 15;
        var query = db.Users.AsQueryable();
        if (!string.IsNullOrWhiteSpace(q)) query = query.Where(u => u.Username.Contains(q) || u.DisplayName.Contains(q) || u.Email.Contains(q));
        if (status == "active") query = query.Where(u => u.IsActive);
        if (status == "inactive") query = query.Where(u => !u.IsActive);
        var total = await query.CountAsync(); page = Math.Max(1, page);
        ViewBag.Q = q; ViewBag.Status = status;
        return View(new PagedResult<AppUser> { Items = await query.OrderBy(u => u.DisplayName).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(), Page = page, PageSize = pageSize, TotalItems = total });
    }

    [Authorize(Roles = "Admin"), HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> UserSave(string? username, string? displayName, string? email, string? role, string? password)
    {
        username = username?.Trim() ?? ""; displayName = displayName?.Trim() ?? ""; email = email?.Trim() ?? ""; role ??= "";
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(displayName) || !new[] { "Admin", "Nhân viên" }.Contains(role)) { TempData["Error"] = "Vui lòng nhập đủ thông tin hợp lệ."; return RedirectToAction(nameof(Users)); }
        if (!string.IsNullOrWhiteSpace(email) && !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(email)) { TempData["Error"] = "Email không hợp lệ."; return RedirectToAction(nameof(Users)); }
        var user = await db.Users.FirstOrDefaultAsync(x => x.Username == username);
        if (user?.Role == "Admin" && role != "Admin" && await db.Users.CountAsync(x => x.Role == "Admin" && x.IsActive) <= 1) { TempData["Error"] = "Không thể hạ quyền Admin cuối cùng đang hoạt động."; return RedirectToAction(nameof(Users)); }
        if (user == null && string.IsNullOrWhiteSpace(password)) { TempData["Error"] = "Tài khoản mới cần có mật khẩu."; return RedirectToAction(nameof(Users)); }
        if (!string.IsNullOrWhiteSpace(password) && password.Length < 8) { TempData["Error"] = "Mật khẩu phải có ít nhất 8 ký tự."; return RedirectToAction(nameof(Users)); }
        var isNew = user == null;
        user ??= new AppUser { Username = username, IsActive = true };
        user.DisplayName = displayName; user.Email = email; user.Role = role;
        if (!string.IsNullOrWhiteSpace(password)) user.PasswordHash = hasher.HashPassword(user, password);
        if (isNew) db.Users.Add(user);
        try
        {
            await db.SaveChangesAsync();
            db.UserActivityLogs.Add(new UserActivityLog { SubjectUserId = user.Id, Action = isNew ? "Tạo tài khoản" : "Cập nhật tài khoản", Actor = User.Identity?.Name ?? "Admin", Details = $"Vai trò: {role}; trạng thái: {(user.IsActive ? "Đang hoạt động" : "Ngừng hoạt động")}" });
            await db.SaveChangesAsync(); TempData["Success"] = "Đã lưu tài khoản.";
        }
        catch (DbUpdateException) { TempData["Error"] = "Tên đăng nhập đã được sử dụng."; }
        return RedirectToAction(nameof(Users));
    }

    [Authorize(Roles = "Admin"), HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Suspend(int id, string? reason)
    {
        reason = reason?.Trim() ?? ""; var user = await db.Users.FindAsync(id);
        if (user == null) return NotFound();
        if (user.Username == User.Identity?.Name) TempData["Error"] = "Không thể tạm ngưng tài khoản đang đăng nhập.";
        else if (string.IsNullOrWhiteSpace(reason)) TempData["Error"] = "Hãy nhập lý do tạm ngưng tài khoản.";
        else if (user.Role == "Admin" && user.IsActive && await db.Users.CountAsync(x => x.Role == "Admin" && x.IsActive) <= 1) TempData["Error"] = "Không thể tạm ngưng Admin cuối cùng đang hoạt động.";
        else if (!user.IsActive) TempData["Error"] = "Tài khoản đã tạm ngưng trước đó.";
        else { user.IsActive = false; user.InactiveReason = reason; user.AccessChangedAt = DateTime.Now; user.AccessChangedBy = User.Identity?.Name; db.UserActivityLogs.Add(new UserActivityLog { SubjectUserId = user.Id, Action = "Tạm ngưng tài khoản", Details = reason, Actor = User.Identity?.Name ?? "Admin" }); await db.SaveChangesAsync(); TempData["Success"] = "Đã tạm ngưng tài khoản; phiên hiện tại sẽ bị từ chối ở yêu cầu kế tiếp."; }
        return RedirectToAction(nameof(Users));
    }

    [Authorize(Roles = "Admin"), HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Activate(int id)
    {
        var user = await db.Users.FindAsync(id); if (user == null) return NotFound();
        if (user.IsActive) TempData["Error"] = "Tài khoản này đang hoạt động.";
        else { user.IsActive = true; user.InactiveReason = null; user.AccessChangedAt = DateTime.Now; user.AccessChangedBy = User.Identity?.Name; db.UserActivityLogs.Add(new UserActivityLog { SubjectUserId = user.Id, Action = "Kích hoạt tài khoản", Actor = User.Identity?.Name ?? "Admin" }); await db.SaveChangesAsync(); TempData["Success"] = "Đã kích hoạt tài khoản."; }
        return RedirectToAction(nameof(Users));
    }

    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> UserHistory(int? id, int page = 1)
    {
        const int pageSize = 20;
        var query = db.UserActivityLogs.AsNoTracking().Include(log => log.SubjectUser).AsQueryable();
        if (id.HasValue)
        {
            var user = await db.Users.FindAsync(id.Value);
            if (user == null) return NotFound();
            ViewBag.User = user;
            query = query.Where(log => log.SubjectUserId == id.Value);
        }

        page = Math.Max(1, page);
        var total = await query.CountAsync();
        return View(new PagedResult<UserActivityLog>
        {
            Items = await query.OrderByDescending(log => log.OccurredAt).ThenByDescending(log => log.Id)
                .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(),
            Page = page,
            PageSize = pageSize,
            TotalItems = total
        });
    }

    [HttpGet] public IActionResult Login(string? returnUrl = null) { ViewBag.ReturnUrl = returnUrl; return View(); }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(string username, string password, string? returnUrl = null)
    {
        var user = await db.Users.FirstOrDefaultAsync(x => x.Username == username); var valid = false;
        if (user != null)
        {
            var result = hasher.VerifyHashedPassword(user, user.PasswordHash, password); valid = result != PasswordVerificationResult.Failed;
            if (!valid && user.PasswordHash == password) { valid = true; user.PasswordHash = hasher.HashPassword(user, password); }
            else if (result == PasswordVerificationResult.SuccessRehashNeeded) user.PasswordHash = hasher.HashPassword(user, password);
        }
        if (user == null || !valid) { ViewBag.Error = "Tên đăng nhập hoặc mật khẩu không đúng."; ViewBag.ReturnUrl = returnUrl; return View(); }
        if (!user.IsActive) { db.UserActivityLogs.Add(new UserActivityLog { SubjectUserId = user.Id, Action = "Đăng nhập bị chặn", Details = user.InactiveReason ?? "Tài khoản ngừng hoạt động", Actor = user.Username }); await db.SaveChangesAsync(); ViewBag.Error = "Tài khoản của bạn đang bị tạm ngưng. Vui lòng liên hệ quản trị viên."; ViewBag.ReturnUrl = returnUrl; return View(); }
        db.UserActivityLogs.Add(new UserActivityLog { SubjectUserId = user.Id, Action = "Đăng nhập", Actor = user.Username }); await db.SaveChangesAsync();
        var claims = new[] { new Claim(ClaimTypes.Name, user.Username), new Claim(ClaimTypes.Role, user.Role), new Claim("DisplayName", user.DisplayName), new Claim("UserId", user.Id.ToString()) };
        await HttpContext.SignInAsync("Cookies", new ClaimsPrincipal(new ClaimsIdentity(claims, "Cookies")));
        return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl!) : RedirectToAction("Index", "Home");
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize]
    public async Task<IActionResult> Logout() { var id = int.TryParse(User.FindFirst("UserId")?.Value, out var parsed) ? parsed : (int?)null; if (id.HasValue) { db.UserActivityLogs.Add(new UserActivityLog { SubjectUserId = id, Action = "Đăng xuất", Actor = User.Identity?.Name ?? "" }); await db.SaveChangesAsync(); } await HttpContext.SignOutAsync("Cookies"); return RedirectToAction("Login"); }
}
