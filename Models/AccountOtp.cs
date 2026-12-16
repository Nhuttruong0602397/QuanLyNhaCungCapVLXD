using System.ComponentModel.DataAnnotations;

namespace QuanLyNhaCungCapVLXD.Models;

public sealed class AccountOtpChallenge
{
    public Guid Id { get; set; }
    [MaxLength(16)] public string Purpose { get; set; } = "";
    [MaxLength(8)] public string Channel { get; set; } = "";
    [MaxLength(160)] public string Destination { get; set; } = "";
    [MaxLength(100)] public string Username { get; set; } = "";
    public int? UserId { get; set; }
    [MaxLength(64)] public string? PasswordVersion { get; set; }
    [MaxLength(120)] public string? PendingName { get; set; }
    [MaxLength(30)] public string? PendingRole { get; set; }
    [MaxLength(500)] public string? PendingPasswordHash { get; set; }
    [MaxLength(500)] public string? EncryptedCode { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? DispatchStartedAt { get; set; }
    public DateTime? SentAt { get; set; }
    public DateTime? UsedAt { get; set; }
    public int FailedAttempts { get; set; }
}

public record OtpDeliveryChoice(bool Email, bool Sms);
public record OtpVerificationPage(Guid Id, string Purpose);

public sealed class OtpResetRequest
{
    [Required, StringLength(100)] public string Username { get; set; } = "";
    [Required, StringLength(8)] public string Channel { get; set; } = "";
}

public sealed class OtpContactRequest
{
    [Required, StringLength(8)] public string Channel { get; set; } = "";
    [Required, StringLength(160)] public string Contact { get; set; } = "";
    [Required, DataType(DataType.Password)] public string Password { get; set; } = "";
}
