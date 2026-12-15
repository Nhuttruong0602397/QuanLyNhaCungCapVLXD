# StarUML models — Quản lý nhà cung cấp VLXD

Tệp `QuanLyNhaCungCapVLXD.mdj` là dự án StarUML 8, tạo từ yêu cầu trong PDF bạn gửi và đối chiếu với mã nguồn hiện có trong `QuanLyNhaCungCapVLXD`.

## Sơ đồ trong dự án

- 1 sơ đồ ngữ cảnh C4 và 1 sơ đồ kiến trúc container.
- 3 DFD: mức ngữ cảnh, mức 1 cho mua hàng/kiểm tra và mức 1 cho đánh giá/thông báo.
- 2 BPMN: đề nghị mua hàng và giao nhận/kiểm tra chất lượng.
- 2 flowchart: lưu đề nghị mua và lưu phiếu kiểm tra.
- 2 ERD: lược đồ EF Core hiện trạng và lược đồ 3NF đề xuất.
- 1 use case, 2 class, 2 sequence có nhánh `alt`, và 2 activity.

## Bố cục và luồng BPMN

Đã thay các task xử lý hệ thống bằng task BPMN cơ bản để bỏ biểu tượng bánh răng. Gateway chỉ giữ nhãn điều kiện trên các nhánh. Các đường luồng trong BPMN và flowchart đã được bố trí riêng, tránh cắt qua task khác hoặc chồng lên nhánh kế bên. Trường hợp dữ liệu cần sửa kết thúc ở nhánh “cần gửi lại”; người dùng gửi biểu mẫu đã sửa để bắt đầu lượt xử lý mới.

## Phân biệt hiện trạng và đề xuất

ERD “Hiện trạng EF Core” phản ánh các entity và quan hệ đang khai báo. ERD “Đề xuất chuẩn hóa 3NF” là hướng cải tiến riêng, chưa được triển khai vào entity, `AppDbContext` hoặc migration. Các khác biệt chính gồm khóa ngoại cho nhóm vật tư, tách dòng mặt hàng khỏi đề nghị mua, dùng `PurchaseOrderLine` cho tất cả dòng đơn, thay `CriteriaJson` bằng bảng chi tiết điểm và liên kết rõ đề nghị với đơn mua.

Sơ đồ kiến trúc mô tả ứng dụng ASP.NET Core MVC, EF Core, SQL Server và lưu tệp cục bộ. Ứng dụng được thể hiện theo kiến trúc MVC hiện có, không giả định có REST API hoặc cổng đăng nhập nhà cung cấp.

## Mở tệp

Mở `QuanLyNhaCungCapVLXD.mdj` bằng StarUML. Phiên StarUML đang chạy trên máy được nhận diện ở chế độ **TRIAL EXPIRED — VIEWER MODE**; tệp vẫn mở để xem, còn chỉnh sửa/lưu có thể cần phiên bản được kích hoạt.
