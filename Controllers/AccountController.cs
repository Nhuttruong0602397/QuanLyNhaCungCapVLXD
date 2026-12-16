using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QuanLyNhaCungCapVLXD.Data;
using QuanLyNhaCungCapVLXD.Models;
using QuanLyNhaCungCapVLXD.Services;
using Microsoft.AspNetCore.RateLimiting;

namespace QuanLyNhaCungCapVLXD.Controllers;

public class AccountController(AppDbContext db, IPasswordHasher<AppUser> hasher, AccountOtpService otp) : Controller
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
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(displayName) || !new[] { "Admin", "Nhân viên", "Khách" }.Contains(role)) { TempData["Error"] = "Vui lòng nhập đủ thông tin hợp lệ."; return RedirectToAction(nameof(Users)); }
        if (!string.IsNullOrWhiteSpace(email) && !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(email)) { TempData["Error"] = "Email không hợp lệ."; return RedirectToAction(nameof(Users)); }
        var user = await db.Users.FirstOrDefaultAsync(x => x.Username == username);
        if (user?.Role == "Admin" && role != "Admin" && await db.Users.CountAsync(x => x.Role == "Admin" && x.IsActive) <= 1) { TempData["Error"] = "Không thể hạ quyền Admin cuối cùng đang hoạt động."; return RedirectToAction(nameof(Users)); }
        if (user == null && string.IsNullOrWhiteSpace(password)) { TempData["Error"] = "Tài khoản mới cần có mật khẩu."; return RedirectToAction(nameof(Users)); }
        if (!string.IsNullOrWhiteSpace(password) && password.Length < 8) { TempData["Error"] = "Mật khẩu phải có ít nhất 8 ký tự."; return RedirectToAction(nameof(Users)); }
        var isNew = user == null;
        user ??= new AppUser { Username = username, IsActive = true };
        user.DisplayName = displayName; user.Email = email; user.Role = role;
        if (!string.IsNullOrWhiteSpace(password))
        {
            user.PasswordHash = hasher.HashPassword(user, password);
            user.RecoveryCodeHash = null;
        }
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

    [AllowAnonymous, HttpGet]
    public IActionResult Register() => RegisterForm(new RegisterInput());

    [AllowAnonymous, HttpPost, ValidateAntiForgeryToken, EnableRateLimiting("otp-send")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Register(RegisterInput input)
    {
        if (!AccountOtpService.IsCustomerRole(input.Role))
            ModelState.AddModelError(nameof(input.Role), "Hãy chọn vai trò Khách hoặc Nhân viên.");
        if (!ModelState.IsValid) return RegisterForm(input);
        var username = input.Username.Trim();
        if (await db.Users.AnyAsync(user => user.Username == username))
        {
            ModelState.AddModelError(nameof(input.Username), "Tên đăng nhập đã được sử dụng.");
            return RegisterForm(input);
        }

        var user = new AppUser
        {
            Username = username,
            DisplayName = input.DisplayName.Trim(),
            Role = input.Role
        };
        user.PasswordHash = hasher.HashPassword(user, input.Password);
        if (!string.IsNullOrEmpty(input.Channel))
        {
            var destination = AccountOtpService.NormalizeDestination(input.Channel, input.Contact);
            if (destination == null)
            {
                ModelState.AddModelError(nameof(input.Contact), "Email hoặc số điện thoại không hợp lệ.");
                return RegisterForm(input);
            }
            var queued = await otp.EnqueueAsync(new AccountOtpChallenge
            {
                Purpose = AccountOtpService.Register, Channel = input.Channel, Destination = destination,
                Username = user.Username, PendingName = user.DisplayName, PendingRole = user.Role,
                PendingPasswordHash = user.PasswordHash
            });
            if (!queued.HasValue)
            {
                ModelState.AddModelError("", "Kênh OTP chưa khả dụng hoặc bạn đã yêu cầu mã gần đây. Hãy thử lại sau.");
                return RegisterForm(input);
            }

            return RedirectToAction("Verify", "Otp", new { id = queued.Value, purpose = AccountOtpService.Register });
        }

        var code = NewRecoveryCode();
        user.RecoveryCodeHash = HashCode(code);
        db.Users.Add(user);
        db.UserActivityLogs.Add(new UserActivityLog { SubjectUser = user, Action = "Đăng ký tài khoản", Actor = username });
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            if (!await db.Users.AnyAsync(existing => existing.Username == username)) throw;
            ModelState.AddModelError(nameof(input.Username), "Tên đăng nhập đã được sử dụng.");
            return RegisterForm(input);
        }

        return View("RecoveryCode", code);
    }

    private IActionResult RegisterForm(RegisterInput input)
    {
        ViewBag.Delivery = otp.Availability;
        return View("Register", input);
    }

    [AllowAnonymous, HttpGet]
    public IActionResult ForgotPassword() => View(new ResetPasswordInput());

    [AllowAnonymous, HttpPost, ValidateAntiForgeryToken]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> ForgotPassword(ResetPasswordInput input)
    {
        if (!ModelState.IsValid) return View(input);
        var username = input.Username.Trim();
        var submittedHash = HashCode(input.RecoveryCode.ToUpperInvariant());
        var candidate = db.Users.Where(user => user.Username == username && user.IsActive
            && user.RecoveryCodeHash == submittedHash);
        var user = await candidate.AsNoTracking().SingleOrDefaultAsync();
        if (user != null)
        {
            var newCode = NewRecoveryCode();
            var newCodeHash = HashCode(newCode);
            var passwordHash = hasher.HashPassword(user, input.Password);
            await using var transaction = await db.Database.BeginTransactionAsync();
            var updated = await candidate.ExecuteUpdateAsync(update => update
                .SetProperty(account => account.PasswordHash, passwordHash)
                .SetProperty(account => account.RecoveryCodeHash, newCodeHash));
            if (updated == 1)
            {
                db.UserActivityLogs.Add(new UserActivityLog { SubjectUserId = user.Id,
                    Action = "Khôi phục mật khẩu", Actor = user.Username });
                await db.SaveChangesAsync();
                await transaction.CommitAsync();
                return View("RecoveryCode", newCode);
            }
        }

        ModelState.AddModelError("", "Tên đăng nhập hoặc mã khôi phục không hợp lệ.");
        return View(input);
    }

    [Authorize, HttpGet]
    public IActionResult RecoverySettings() => View(new RecoverySettingsInput());

    [Authorize, HttpPost, ValidateAntiForgeryToken]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> RecoverySettings(RecoverySettingsInput input)
    {
        if (!ModelState.IsValid) return View(input);
        if (!int.TryParse(User.FindFirstValue("UserId"), out var id)) return Challenge();
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(account => account.Id == id && account.IsActive);
        if (user == null) return Challenge();
        if (hasher.VerifyHashedPassword(user, user.PasswordHash, input.Password) == PasswordVerificationResult.Failed)
        {
            ModelState.AddModelError(nameof(input.Password), "Mật khẩu hiện tại không đúng.");
            return View(input);
        }

        var code = NewRecoveryCode();
        var codeHash = HashCode(code);
        var updated = await db.Users.Where(account => account.Id == id && account.IsActive
                && account.PasswordHash == user.PasswordHash && account.RecoveryCodeHash == user.RecoveryCodeHash)
            .ExecuteUpdateAsync(update => update.SetProperty(account => account.RecoveryCodeHash, codeHash));
        if (updated == 0)
        {
            ModelState.AddModelError("", "Thông tin tài khoản vừa thay đổi. Hãy thử lại.");
            return View(input);
        }
        return View("RecoveryCode", code);
    }

    internal const string PasswordVersionClaim = "PasswordVersion";
    internal static string PasswordVersion(string passwordHash) => HashCode(passwordHash);
    internal static string NewRecoveryCode() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    internal static string HashCode(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    [HttpGet] public IActionResult Login(string? returnUrl = null) { ViewBag.ReturnUrl = returnUrl; return View(); }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(string username, string password, string? returnUrl = null)
    {
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrEmpty(password))
        {
            ViewBag.Error = "Vui lòng nhập tên đăng nhập và mật khẩu.";
            ViewBag.ReturnUrl = returnUrl;
            return View();
        }
        var user = await db.Users.FirstOrDefaultAsync(x => x.Username == username.Trim()); var valid = false;
        if (user != null)
        {
            var result = hasher.VerifyHashedPassword(user, user.PasswordHash, password); valid = result != PasswordVerificationResult.Failed;
            if (!valid && user.PasswordHash == password) { valid = true; user.PasswordHash = hasher.HashPassword(user, password); }
            else if (result == PasswordVerificationResult.SuccessRehashNeeded) user.PasswordHash = hasher.HashPassword(user, password);
        }
        if (user == null || !valid) { ViewBag.Error = "Tên đăng nhập hoặc mật khẩu không đúng."; ViewBag.ReturnUrl = returnUrl; return View(); }
        if (!user.IsActive) { db.UserActivityLogs.Add(new UserActivityLog { SubjectUserId = user.Id, Action = "Đăng nhập bị chặn", Details = user.InactiveReason ?? "Tài khoản ngừng hoạt động", Actor = user.Username }); await db.SaveChangesAsync(); ViewBag.Error = "Tài khoản của bạn đang bị tạm ngưng. Vui lòng liên hệ quản trị viên."; ViewBag.ReturnUrl = returnUrl; return View(); }
        db.UserActivityLogs.Add(new UserActivityLog { SubjectUserId = user.Id, Action = "Đăng nhập", Actor = user.Username }); await db.SaveChangesAsync();
        var claims = new[] { new Claim(ClaimTypes.Name, user.Username), new Claim(ClaimTypes.Role, user.Role), new Claim("DisplayName", user.DisplayName), new Claim("UserId", user.Id.ToString()), new Claim(PasswordVersionClaim, PasswordVersion(user.PasswordHash)) };
        await HttpContext.SignInAsync("Cookies", new ClaimsPrincipal(new ClaimsIdentity(claims, "Cookies")));
        return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl!) : RedirectToAction("Index", "Home");
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize]
    public async Task<IActionResult> Logout() { var id = int.TryParse(User.FindFirst("UserId")?.Value, out var parsed) ? parsed : (int?)null; if (id.HasValue) { db.UserActivityLogs.Add(new UserActivityLog { SubjectUserId = id, Action = "Đăng xuất", Actor = User.Identity?.Name ?? "" }); await db.SaveChangesAsync(); } await HttpContext.SignOutAsync("Cookies"); return RedirectToAction("Login"); }
}
