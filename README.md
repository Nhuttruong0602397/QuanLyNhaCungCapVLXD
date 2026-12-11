# Quản lý và đánh giá hiệu suất nhà cung cấp VLXD

Ứng dụng ASP.NET Core MVC trên .NET 10, Entity Framework Core 10 và SQL Server. Schema được quản lý bằng EF Core Migrations; khi khởi động, ứng dụng áp dụng các migration còn thiếu rồi nạp dữ liệu demo nếu database đang trống.

## Chạy ứng dụng

1. Cài .NET 10 SDK và SQL Server LocalDB (hoặc SQL Server).
2. Kiểm tra `ConnectionStrings:DefaultConnection` trong `appsettings.json`; đổi `Server`/database nếu cần.
3. Chạy `dotnet restore`, sau đó `dotnet run`.
4. Đăng nhập demo bằng `admin / admin123` hoặc `nhanvien / 123456`.

Tạo migration tiếp theo bằng `dotnet tool restore` rồi `dotnet tool run dotnet-ef migrations add TenMigration`. Database được cập nhật tự động lúc ứng dụng khởi động.

## Phạm vi hiện có

- Đăng nhập cookie, phân quyền Admin/Nhân viên, mật khẩu băm bằng ASP.NET Core PasswordHasher.
- Quản lý nhà cung cấp, nhóm vật liệu, vật liệu, đơn hàng nhiều dòng và giao nhận theo từng dòng vật liệu.
- Điểm đánh giá lấy từ đơn đã giao và dữ liệu nghiệm thu; lọc theo nhóm và thời gian. Giá chỉ so sánh cùng mã vật liệu; thiếu tiêu chí sẽ không xếp hạng.
- Trang chi tiết nhà cung cấp có lịch sử đơn, vật liệu đã mua và xu hướng giao đúng hạn; báo cáo có biểu đồ chi tiêu theo tháng.
- Báo cáo lịch sử đơn hàng xuất CSV UTF-8.

Tài khoản demo chỉ dùng cho môi trường đồ án. Hãy đổi mật khẩu trước khi triển khai.
