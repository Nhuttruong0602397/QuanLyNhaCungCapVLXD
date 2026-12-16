using System.ComponentModel.DataAnnotations;

namespace QuanLyNhaCungCapVLXD.Models;

public class RegisterInput
{
    public string Role { get; set; } = "Nhân viên";
    [StringLength(8)] public string? Channel { get; set; }
    [StringLength(160)] public string? Contact { get; set; }

    [Display(Name = "Họ và tên"), Required(ErrorMessage = "Hãy nhập họ và tên.")]
    [StringLength(120, ErrorMessage = "Họ và tên tối đa 120 ký tự.")]
    public string DisplayName { get; set; } = "";

    [Display(Name = "Tên đăng nhập"), Required(ErrorMessage = "Hãy nhập tên đăng nhập.")]
    [StringLength(100, ErrorMessage = "Tên đăng nhập tối đa 100 ký tự.")]
    public string Username { get; set; } = "";

    [Display(Name = "Mật khẩu"), Required(ErrorMessage = "Hãy nhập mật khẩu.")]
    [DataType(DataType.Password), StringLength(128, MinimumLength = 8, ErrorMessage = "Mật khẩu phải có từ 8 đến 128 ký tự.")]
    public string Password { get; set; } = "";

    [Display(Name = "Nhập lại mật khẩu"), Required(ErrorMessage = "Hãy nhập lại mật khẩu.")]
    [DataType(DataType.Password), Compare(nameof(Password), ErrorMessage = "Hai mật khẩu không khớp.")]
    public string ConfirmPassword { get; set; } = "";
}

public class ResetPasswordInput
{
    [Display(Name = "Tên đăng nhập"), Required(ErrorMessage = "Hãy nhập tên đăng nhập.")]
    [StringLength(100, ErrorMessage = "Tên đăng nhập tối đa 100 ký tự.")]
    public string Username { get; set; } = "";

    [Display(Name = "Mã khôi phục"), Required(ErrorMessage = "Hãy nhập mã khôi phục.")]
    [RegularExpression("[a-fA-F0-9]{64}", ErrorMessage = "Mã khôi phục gồm 64 ký tự.")]
    public string RecoveryCode { get; set; } = "";

    [Display(Name = "Mật khẩu mới"), Required(ErrorMessage = "Hãy nhập mật khẩu mới.")]
    [DataType(DataType.Password), StringLength(128, MinimumLength = 8, ErrorMessage = "Mật khẩu phải có từ 8 đến 128 ký tự.")]
    public string Password { get; set; } = "";

    [Display(Name = "Nhập lại mật khẩu mới"), Required(ErrorMessage = "Hãy nhập lại mật khẩu mới.")]
    [DataType(DataType.Password), Compare(nameof(Password), ErrorMessage = "Hai mật khẩu không khớp.")]
    public string ConfirmPassword { get; set; } = "";
}

public class RecoverySettingsInput
{
    [Display(Name = "Mật khẩu hiện tại"), Required(ErrorMessage = "Hãy nhập mật khẩu hiện tại.")]
    [DataType(DataType.Password)]
    public string Password { get; set; } = "";
}
