using System.Globalization;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using QuanLyNhaCungCapVLXD.Data;
using QuanLyNhaCungCapVLXD.Models;

namespace QuanLyNhaCungCapVLXD.Services;

public sealed class AccountOtpService(AppDbContext db, IDataProtectionProvider protection, OtpTransport transport)
{
    public const string Register = "register";
    public const string Reset = "reset";
    public const string Contact = "contact";
    public const int MaximumAttempts = 5;
    public OtpDeliveryChoice Availability => transport.Availability;

    public static bool IsCustomerRole(string role) => role is "Khách" or "Nhân viên";

    public static string? NormalizeDestination(string channel, string? input)
    {
        input = input?.Trim();
        if (string.IsNullOrEmpty(input) || input.Length > 160) return null;

        if (channel == OtpTransport.Email)
            return MailAddress.TryCreate(input, out var mail) && mail.Address.Equals(input, StringComparison.Ordinal)
                && mail.Host.Contains('.') ? mail.Address.ToLowerInvariant() : null;

        if (channel != OtpTransport.Sms) return null;
        var phone = Regex.Replace(input, @"[\s().-]", "");
        if (phone.StartsWith('0')) phone = "+84" + phone[1..];
        return Regex.IsMatch(phone, @"^\+[1-9][0-9]{7,14}$") ? phone : null;
    }

    public async Task<Guid?> EnqueueAsync(AccountOtpChallenge challenge)
    {
        if (!transport.IsAvailable(challenge.Channel)) return null;

        var now = DateTime.UtcNow;
        await using var transaction = await db.Database.BeginTransactionAsync();
        await LockIssueAsync("user", challenge.Username.ToUpperInvariant());
        await LockIssueAsync("destination", challenge.Destination);
        var recent = await db.AccountOtpChallenges
            .Where(item => item.CreatedAt >= now.AddHours(-1)
                && (item.Username == challenge.Username || item.Destination == challenge.Destination))
            .Select(item => item.CreatedAt).ToListAsync();
        if (recent.Count >= 5 || recent.Any(created => created >= now.AddMinutes(-1))) return null;

        await db.AccountOtpChallenges.Where(item => item.Username == challenge.Username && item.Purpose == challenge.Purpose
            && item.UsedAt == null && item.ExpiresAt > now).ExecuteUpdateAsync(update => update
                .SetProperty(item => item.UsedAt, now).SetProperty(item => item.EncryptedCode, (string?)null)
                .SetProperty(item => item.PendingPasswordHash, (string?)null));

        challenge.Id = Guid.NewGuid();
        challenge.CreatedAt = now;
        challenge.ExpiresAt = now.AddMinutes(5);
        var code = RandomNumberGenerator.GetInt32(100_000_000).ToString("D8", CultureInfo.InvariantCulture);
        challenge.EncryptedCode = Protector(challenge.Id).Protect(code);
        db.AccountOtpChallenges.Add(challenge);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return challenge.Id;
    }

    public string Decrypt(AccountOtpChallenge challenge) => Protector(challenge.Id).Unprotect(challenge.EncryptedCode!);

    public bool Matches(AccountOtpChallenge challenge, string candidate)
    {
        try
        {
            return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Decrypt(challenge)),
                Encoding.ASCII.GetBytes(candidate));
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    private IDataProtector Protector(Guid id) => protection.CreateProtector("VLXD.AccountOtp.v1", id.ToString("N"));

    private async Task LockIssueAsync(string category, string value)
    {
        var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
        var key = $"AccountOtp:{category}:{fingerprint}";
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @result int;
            EXEC @result = sys.sp_getapplock @Resource = {key}, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 5000;
            IF @result < 0 THROW 50001, 'Unable to acquire the OTP issue lock.', 1;
            """);
    }
}
