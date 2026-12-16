# Quản lý và đánh giá hiệu suất nhà cung cấp VLXD

Ứng dụng ASP.NET Core MVC trên .NET 10, Entity Framework Core 10 và SQL Server. Schema được quản lý bằng EF Core Migrations; khi khởi động, ứng dụng áp dụng các migration còn thiếu rồi nạp dữ liệu demo nếu database đang trống.

## Chạy ứng dụng

1. Cài .NET 10 SDK và SQL Server LocalDB (hoặc SQL Server).
2. Kiểm tra `ConnectionStrings:DefaultConnection` trong `appsettings.json`; đổi `Server`/database nếu cần.
3. Chạy `dotnet restore`, sau đó `dotnet run`.
4. Đăng nhập bằng một trong bốn tài khoản mẫu.

   - Admin: `admin / admin123`
   - Nhân viên: `nhanvien / 123456` và `nhanvien02 / Demo@12345`
   - Khách chỉ xem danh mục: `khach / Khach@12345`

Database trống được nạp một lần với sáu nhà cung cấp và dữ liệu liên kết từ yêu cầu mua đến hóa đơn, nghiệm thu và đổi trả. Có thể chọn ba nhà cung cấp cho Xi măng PCB40 hoặc Đá 1x2 để so sánh giá và tỷ lệ đạt.

Tạo migration tiếp theo bằng `dotnet tool restore` rồi `dotnet tool run dotnet-ef migrations add TenMigration`. Database được cập nhật tự động lúc ứng dụng khởi động.

## Phạm vi hiện có

- Đăng nhập cookie, phân quyền Admin/Nhân viên, mật khẩu băm bằng ASP.NET Core PasswordHasher.
- Quản lý nhà cung cấp, nhóm vật liệu, vật liệu, đơn hàng nhiều dòng và giao nhận theo từng dòng vật liệu.
- Điểm đánh giá lấy từ đơn đã giao và dữ liệu nghiệm thu; lọc theo nhóm và thời gian. Giá chỉ so sánh cùng mã vật liệu; thiếu tiêu chí sẽ không xếp hạng.
- Trang chi tiết nhà cung cấp có lịch sử đơn, vật liệu đã mua và xu hướng giao đúng hạn; báo cáo có biểu đồ chi tiêu theo tháng.
- Báo cáo lịch sử đơn hàng xuất CSV UTF-8.

Tài khoản demo chỉ dùng cho môi trường đồ án. Hãy đổi mật khẩu trước khi triển khai.

## Gửi OTP qua email hoặc SMS

Tài khoản Khách và Nhân viên có thể chọn gửi OTP khi đăng ký. Với tài khoản đã có, đăng nhập rồi mở **Tài khoản và nhật ký → Email và điện thoại khôi phục** để xác thực liên hệ trước khi dùng OTP đặt lại mật khẩu. Email liên hệ do Admin nhập không tự trở thành email khôi phục.

Cấu hình bằng biến môi trường trước khi khởi động ứng dụng. Giữ mật khẩu SMTP và khóa SMS ngoài mã nguồn.

| Kênh | Biến môi trường |
|---|---|
| Email SMTP | `OtpDelivery__Smtp__Host`, `OtpDelivery__Smtp__Port`, `OtpDelivery__Smtp__From`, `OtpDelivery__Smtp__Username`, `OtpDelivery__Smtp__Password` |
| SMS Twilio | `OtpDelivery__Twilio__AccountSid`, `OtpDelivery__Twilio__AuthToken`, và `OtpDelivery__Twilio__From` hoặc `OtpDelivery__Twilio__MessagingServiceSid` |

Email mặc định dùng cổng 587 với STARTTLS. Nếu dùng khóa API Twilio, đặt mã khóa ở `OtpDelivery__Twilio__ApiKeySid` và bí mật của khóa ở `OtpDelivery__Twilio__AuthToken`. Kênh thiếu cấu hình sẽ bị tắt. Cách dùng mã khôi phục vẫn khả dụng.
