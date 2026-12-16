using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using QuanLyNhaCungCapVLXD.Data;
using QuanLyNhaCungCapVLXD.Models;
using QuanLyNhaCungCapVLXD.Services;

namespace QuanLyNhaCungCapVLXD.Controllers;

[AutoValidateAntiforgeryToken, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class OtpController(AppDbContext db, AccountOtpService otp, OtpTransport transport,
    IPasswordHasher<AppUser> hasher) : Controller
{
    [HttpGet, AllowAnonymous]
    public IActionResult Reset() => ResetForm(new OtpResetRequest { Username = User.Identity?.Name ?? "" });

    [HttpPost, AllowAnonymous, EnableRateLimiting("otp-send")]
    public async Task<IActionResult> Reset(OtpResetRequest input)
    {
        if (!ModelState.IsValid || !transport.IsAvailable(input.Channel))
        {
            ModelState.AddModelError("", "Kênh gửi mã đã chọn chưa khả dụng.");
            return ResetForm(input);
        }

        var username = input.Username.Trim();
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(account => account.Username == username && account.IsActive);
        var id = Guid.NewGuid();
        if (user != null && AccountOtpService.IsCustomerRole(user.Role) && Address(user, input.Channel) is { } destination)
        {
            id = await otp.EnqueueAsync(ForAccount(user, input.Channel, destination, AccountOtpService.Reset)) ?? id;
        }

        return RedirectToAction(nameof(Verify), new { id, purpose = AccountOtpService.Reset });
    }

    [HttpGet, Authorize(Roles = "Khách,Nhân viên")]
    public async Task<IActionResult> Contact()
    {
        var user = await CurrentAccountAsync();
        return user == null ? Challenge() : ContactForm(new OtpContactRequest(), user);
    }

    [HttpPost, Authorize(Roles = "Khách,Nhân viên"), EnableRateLimiting("otp-send")]
    public async Task<IActionResult> Contact(OtpContactRequest input)
    {
        var user = await CurrentAccountAsync();
        if (user == null) return Challenge();
        if (!ModelState.IsValid) return ContactForm(input, user);

        var destination = AccountOtpService.NormalizeDestination(input.Channel, input.Contact);
        if (destination == null || !transport.IsAvailable(input.Channel))
        {
            ModelState.AddModelError(nameof(input.Contact), "Hãy nhập email hoặc số điện thoại hợp lệ và chọn kênh đang khả dụng.");
            return ContactForm(input, user);
        }
        if (hasher.VerifyHashedPassword(user, user.PasswordHash, input.Password) == PasswordVerificationResult.Failed)
        {
            ModelState.AddModelError(nameof(input.Password), "Mật khẩu hiện tại không đúng.");
            return ContactForm(input, user);
        }

        var queued = await otp.EnqueueAsync(ForAccount(user, input.Channel, destination, AccountOtpService.Contact));
        if (!queued.HasValue)
        {
            ModelState.AddModelError("", "Bạn đã yêu cầu mã gần đây. Hãy thử lại sau.");
            return ContactForm(input, user);
        }

        return RedirectToAction(nameof(Verify), new { id = queued.Value, purpose = AccountOtpService.Contact });
    }

    [HttpGet, AllowAnonymous]
    public IActionResult Verify(Guid id, string? purpose) => View(Page(id, purpose));

    [HttpPost, AllowAnonymous]
    public async Task<IActionResult> Verify(Guid id, string? purpose, string? code, string? password, string? confirmPassword)
    {
        var page = Page(id, purpose);
        if (!ModelState.IsValid || code is not { Length: 8 } || !code.All(char.IsAsciiDigit))
        {
            ModelState.AddModelError("", "Hãy nhập mã OTP gồm 8 chữ số.");
            return View(page);
        }

        await using var transaction = await db.Database.BeginTransactionAsync();
        var challenge = await db.AccountOtpChallenges
            .FromSqlInterpolated($"SELECT * FROM dbo.AccountOtpChallenges WITH (UPDLOCK, HOLDLOCK) WHERE Id = {id}")
            .SingleOrDefaultAsync();
        if (challenge == null || challenge.Purpose != page.Purpose || challenge.UsedAt != null
            || challenge.ExpiresAt <= DateTime.UtcNow || challenge.FailedAttempts >= AccountOtpService.MaximumAttempts
            || challenge.SentAt == null || challenge.EncryptedCode == null)
            return InvalidCode(page);

        if (challenge.Purpose == AccountOtpService.Contact && CurrentId() != challenge.UserId)
            return InvalidCode(page);

        if (!otp.Matches(challenge, code))
        {
            challenge.FailedAttempts++;
            if (challenge.FailedAttempts == AccountOtpService.MaximumAttempts) ClearSecrets(challenge);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            return InvalidCode(page);
        }

        string? recoveryCode = null;
        var isRegister = challenge.Purpose == AccountOtpService.Register;
        AppUser user;
        if (isRegister)
        {
            if (challenge.PendingPasswordHash == null || challenge.PendingName == null || challenge.PendingRole == null
                || !AccountOtpService.IsCustomerRole(challenge.PendingRole)
                || await db.Users.AnyAsync(account => account.Username == challenge.Username))
                return InvalidCode(page);
            if (await ContactInUse(challenge, null)) return ContactConflict(page);

            user = new AppUser { Username = challenge.Username, DisplayName = challenge.PendingName,
                Role = challenge.PendingRole, PasswordHash = challenge.PendingPasswordHash };
            UpdateContact(user, challenge);
            if (challenge.Channel == OtpTransport.Email) user.Email = challenge.Destination;
            db.Users.Add(user);
        }
        else
        {
            var current = await db.Users.FromSqlInterpolated(
                $"SELECT * FROM dbo.Users WITH (UPDLOCK, HOLDLOCK) WHERE Id = {challenge.UserId}").SingleOrDefaultAsync();
            if (current == null || !current.IsActive || !AccountOtpService.IsCustomerRole(current.Role)
                || AccountController.PasswordVersion(current.PasswordHash) != challenge.PasswordVersion)
                return InvalidCode(page);
            user = current;
        }

        if (challenge.Purpose == AccountOtpService.Reset)
        {
            if (!string.Equals(Address(user, challenge.Channel), challenge.Destination, StringComparison.Ordinal))
                return InvalidCode(page);
            if (password is not { Length: >= 8 and <= 128 } || string.IsNullOrWhiteSpace(password) || password != confirmPassword)
            {
                ModelState.AddModelError("", "Mật khẩu mới cần từ 8 đến 128 ký tự và hai lần nhập phải khớp.");
                return View(page);
            }
            user.PasswordHash = hasher.HashPassword(user, password);
        }
        else if (challenge.Purpose == AccountOtpService.Contact)
        {
            if (await ContactInUse(challenge, user.Id)) return ContactConflict(page);
            UpdateContact(user, challenge);
        }

        if (isRegister || challenge.Purpose == AccountOtpService.Reset)
        {
            recoveryCode = AccountController.NewRecoveryCode();
            user.RecoveryCodeHash = AccountController.HashCode(recoveryCode);
        }
        challenge.UsedAt = DateTime.UtcNow;
        ClearSecrets(challenge);
        db.UserActivityLogs.Add(new UserActivityLog { SubjectUser = user, Actor = user.Username,
            Action = challenge.Purpose switch
            {
                AccountOtpService.Register => "Đăng ký tài khoản bằng OTP",
                AccountOtpService.Reset => "Đặt mật khẩu bằng OTP",
                _ => "Xác thực liên hệ bằng OTP"
            } });

        try
        {
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        catch (DbUpdateException) when (isRegister || challenge.Purpose == AccountOtpService.Contact)
        {
            return ContactConflict(page);
        }

        if (challenge.Purpose == AccountOtpService.Contact)
        {
            TempData["Success"] = "Đã xác thực kênh khôi phục mật khẩu.";
            return RedirectToAction(nameof(Contact));
        }

        if (challenge.Purpose == AccountOtpService.Reset && CurrentId() == user.Id)
        {
            await HttpContext.SignOutAsync("Cookies");
            HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity());
        }
        return View("~/Views/Account/RecoveryCode.cshtml", recoveryCode);
    }

    private static AccountOtpChallenge ForAccount(AppUser user, string channel, string destination, string purpose) => new()
    {
        UserId = user.Id, Username = user.Username, PasswordVersion = AccountController.PasswordVersion(user.PasswordHash),
        Channel = channel, Destination = destination, Purpose = purpose
    };

    private static string? Address(AppUser user, string channel) =>
        channel == OtpTransport.Email ? user.VerifiedEmail : user.VerifiedPhone;

    private static void UpdateContact(AppUser user, AccountOtpChallenge challenge)
    {
        if (challenge.Channel == OtpTransport.Email) user.VerifiedEmail = challenge.Destination;
        else user.VerifiedPhone = challenge.Destination;
    }

    private Task<bool> ContactInUse(AccountOtpChallenge challenge, int? excludeUserId) =>
        db.Users.AnyAsync(user => user.Id != excludeUserId && (challenge.Channel == OtpTransport.Email
            ? user.VerifiedEmail == challenge.Destination : user.VerifiedPhone == challenge.Destination));

    private static void ClearSecrets(AccountOtpChallenge challenge)
    {
        challenge.EncryptedCode = null;
        challenge.PendingPasswordHash = null;
    }

    private int? CurrentId() => int.TryParse(User.FindFirstValue("UserId"), out var id) ? id : null;

    private Task<AppUser?> CurrentAccountAsync() =>
        db.Users.AsNoTracking().SingleOrDefaultAsync(user => user.Id == CurrentId() && user.IsActive);

    private IActionResult ResetForm(OtpResetRequest input)
    {
        ViewBag.Delivery = otp.Availability;
        return View("Reset", input);
    }

    private IActionResult ContactForm(OtpContactRequest input, AppUser user)
    {
        ViewBag.Delivery = otp.Availability;
        ViewBag.HasEmail = user.VerifiedEmail != null;
        ViewBag.HasPhone = user.VerifiedPhone != null;
        return View("Contact", input);
    }

    private IActionResult InvalidCode(OtpVerificationPage page)
    {
        ModelState.AddModelError("", "Mã OTP chưa được gửi, không hợp lệ hoặc đã hết hạn. Hãy kiểm tra lại hoặc yêu cầu mã mới.");
        return View("Verify", page);
    }

    private IActionResult ContactConflict(OtpVerificationPage page)
    {
        ModelState.AddModelError("", "Tên đăng nhập hoặc liên hệ này đã được sử dụng.");
        return View("Verify", page);
    }

    private static OtpVerificationPage Page(Guid id, string? purpose) =>
        new(id, purpose is AccountOtpService.Register or AccountOtpService.Contact ? purpose : AccountOtpService.Reset);
}
