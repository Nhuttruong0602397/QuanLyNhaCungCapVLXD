using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using QuanLyNhaCungCapVLXD.Controllers;
using QuanLyNhaCungCapVLXD.Models;

namespace QuanLyNhaCungCapVLXD.Data;

/// <summary>
/// Idempotent, explicitly labeled SQL seed rows for exercising the new workflows.
/// Existing business rows are never changed or removed.
/// </summary>
public static class FeatureSampleData
{
    public static async Task InitializeAsync(AppDbContext db, IPasswordHasher<AppUser> hasher)
    {
        var admin = await db.Users.FirstOrDefaultAsync(x => x.Role == "Admin");
        if (admin == null) return;

        var staffDefinitions = new[]
        {
            ("nhanvien01", "Nguyễn Văn An", "nguyenvanan.demo@example.local", true),
            ("nhanvien02", "Trần Văn Bình", "tranvanbinh.demo@example.local", true),
            ("nhanvien03", "Lê Văn Nam", "levannam.demo@example.local", false),
            ("nhanvien04", "Phạm Thu Hà", "phamthuha.demo@example.local", true)
        };
        foreach (var item in staffDefinitions)
        {
            if (await db.Users.AnyAsync(x => x.Username == item.Item1)) continue;
            var user = new AppUser { Username = item.Item1, DisplayName = item.Item2, Email = item.Item3,
                Role = "Nhân viên", IsActive = item.Item4,
                InactiveReason = item.Item4 ? null : "Tạm ngưng tài khoản mẫu để kiểm thử quy trình khóa/mở.",
                AccessChangedAt = item.Item4 ? null : DateTime.Now,
                AccessChangedBy = item.Item4 ? null : admin.Username };
            user.PasswordHash = hasher.HashPassword(user, "Demo@12345");
            db.Users.Add(user);
            await db.SaveChangesAsync();
            if (!item.Item4) db.UserActivityLogs.Add(new UserActivityLog { SubjectUserId = user.Id,
                Action = "Tạm ngưng tài khoản", Details = user.InactiveReason!, Actor = admin.Username,
                OccurredAt = DateTime.Now.AddDays(-2) });
        }

        var sampleSuppliers = new[]
        {
            new Supplier { Code = "NCC-DEMO-004", Name = "VLXD An Phú (mẫu)", Address = "TP. Hồ Chí Minh",
                Contact = "Nguyễn Minh An", Email = "anphu@example.local" },
            new Supplier { Code = "NCC-DEMO-005", Name = "Vật liệu Tân Thành (mẫu)", Address = "Đồng Nai",
                Contact = "Trần Hoài Nam", Email = "tanthanh@example.local" },
            new Supplier { Code = "NCC-DEMO-006", Name = "VLXD Bình Minh (mẫu)", Address = "Bình Dương",
                Contact = "Lê Thu Bình", Email = "binhminh@example.local" }
        };
        foreach (var supplier in sampleSuppliers)
        {
            if (!await db.Suppliers.AnyAsync(x => x.Code == supplier.Code))
                db.Suppliers.Add(supplier);
        }
        await db.SaveChangesAsync();

        var suppliers = await db.Suppliers.Where(x => x.Active).OrderBy(x => x.Id).ToListAsync();
        var materials = await db.Materials.OrderBy(x => x.Id).ToListAsync();
        if (suppliers.Count == 0 || materials.Count == 0) return;
        var cement = materials.FirstOrDefault(x => x.Unit.Contains("bao", StringComparison.OrdinalIgnoreCase)) ?? materials[0];

        // Three suppliers × three months of purchase history for the same real material/unit.
        var knownProviderIds = await db.PurchaseOrders.Where(x => x.MaterialId == cement.Id).Select(x => x.SupplierId)
            .Union(db.PurchaseOrderLines.Where(x => x.MaterialId == cement.Id).Select(x => x.PurchaseOrder!.SupplierId))
            .Distinct().ToListAsync();
        var priceSuppliers = suppliers.Where(x => knownProviderIds.Contains(x.Id)).Take(3).ToList();
        var priceBases = new[] { 85000m, 87000m, 82000m };
        for (var si = 0; si < priceSuppliers.Count; si++)
        for (var monthOffset = 2; monthOffset >= 0; monthOffset--)
        {
            var date = new DateTime(DateTime.Today.AddMonths(-monthOffset).Year, DateTime.Today.AddMonths(-monthOffset).Month, 10);
            var code = $"DEMO-PRICE-{priceSuppliers[si].Id}-{date:yyMM}";
            if (await db.PurchaseOrders.AnyAsync(x => x.Code == code)) continue;
            var price = priceBases[si] + (monthOffset == 2 ? 3000 : monthOffset == 1 ? 1000 : 0);
            db.PurchaseOrders.Add(new PurchaseOrder { Code = code, SupplierId = priceSuppliers[si].Id,
                MaterialId = cement.Id, Quantity = 100, ReceivedQuantity = 100, UnitPrice = price,
                OrderDate = date, ExpectedDate = date.AddDays(3), DeliveredDate = date.AddDays(3),
                Status = "Đã giao", Quality = "Đạt yêu cầu",
                Note = "DỮ LIỆU MẪU KIỂM THỬ: lịch sử giá theo tháng; có thể thao tác như đơn mua hàng." });
        }
        // Broaden the demo price history to the other catalog materials too.
        // These are explicitly marked purchase-history test rows and are normal editable orders.
        foreach (var material in materials.Where(x => x.Id != cement.Id))
        {
            var providers = material.Unit.Contains("kg", StringComparison.OrdinalIgnoreCase)
                ? suppliers.Take(Math.Min(2, suppliers.Count)).ToList()
                : suppliers.Count > 1 ? new List<Supplier> { suppliers[0], suppliers[^1] } : suppliers;
            // Keep the steel demo history to the two current-month offers.
            var firstMonthOffset = material.Name == "Thép xây dựng D16" ? 0 : 2;
            for (var si = 0; si < providers.Count; si++)
            for (var monthOffset = firstMonthOffset; monthOffset >= 0; monthOffset--)
            {
                var month = DateTime.Today.AddMonths(-monthOffset);
                var date = new DateTime(month.Year, month.Month, 10);
                var code = $"DEMO-PRICE-{material.Id}-{providers[si].Id}-{date:yyMM}";
                if (await db.PurchaseOrders.AnyAsync(x => x.Code == code)) continue;
                var factor = si == 0 ? 1.00m : 1.04m;
                var price = Math.Round(material.ReferencePrice * factor + monthOffset * 250m, 0);
                db.PurchaseOrders.Add(new PurchaseOrder { Code = code, SupplierId = providers[si].Id,
                    MaterialId = material.Id, Quantity = 50, ReceivedQuantity = 50, UnitPrice = price,
                    OrderDate = date, ExpectedDate = date.AddDays(3), DeliveredDate = date.AddDays(3),
                    Status = "Đã giao", Quality = "Đạt yêu cầu",
                    Note = "DỮ LIỆU MẪU KIỂM THỬ: lịch sử giá cho vật liệu này; chỉnh sửa/xóa theo nghiệp vụ." });
            }
        }
        await db.SaveChangesAsync();

        var staff = await db.Users.Where(x => x.Role == "Nhân viên").OrderBy(x => x.Username).ToListAsync();
        var delivered = await db.PurchaseOrders.Where(x => x.DeliveredDate.HasValue && x.ReceivedQuantity > 0)
            .OrderBy(x => x.OrderDate).ToListAsync();
        var outcomeNames = new[] { "Đạt một phần", "Đạt", "Không đạt", "Đạt", "Đạt một phần" };
        var defects = new[]
        {
            "Mẫu kiểm thử: một số bao rách, có dấu hiệu ẩm; xác nhận theo tình trạng thực tế khi nghiệm thu.",
            "Mẫu kiểm thử: quy cách và bao bì đạt; cần đối chiếu chứng từ lô hàng.",
            "Mẫu kiểm thử: lô hàng không đạt quy cách; cần ghi rõ vị trí/lý do và ảnh minh chứng.",
            "Mẫu kiểm thử: đủ số lượng, không phát hiện lỗi bằng mắt thường.",
            "Mẫu kiểm thử: một phần vật liệu sai quy cách; phân loại số lượng đạt và lỗi."
        };
        if (delivered.Count > 0 && staff.Count > 0)
        for (var i = 0; i < 5; i++)
        {
            var code = $"KTCL-DEMO-{i + 1:000}";
            if (await db.QualityInspections.AnyAsync(x => x.Code == code)) continue;
            var order = delivered[i % delivered.Count];
            var received = Math.Max(.01m, Math.Round(order.ReceivedQuantity * .4m, 2));
            var rejected = i switch { 0 => Math.Max(.01m, Math.Round(received * .05m, 2)), 2 => received,
                4 => Math.Max(.01m, Math.Round(received * .1m, 2)), _ => 0m };
            var accepted = received - rejected;
            var outcome = rejected == 0 ? "Đạt" : accepted == 0 ? "Không đạt" : "Đạt một phần";
            db.QualityInspections.Add(new QualityInspection { Code = code, PurchaseOrderId = order.Id,
                MaterialId = order.MaterialId, QuantityReceived = received, AcceptedQuantity = accepted,
                RejectedQuantity = rejected, Outcome = outcome, DefectDescription = defects[i],
                ServiceRating = i == 2 ? 55 : 80 + i * 3,
                InspectorId = staff[i % staff.Count].Id,
                InspectedAt = order.DeliveredDate!.Value.Date.AddDays(Math.Min(i, 1)) });
        }
        await db.SaveChangesAsync();

        var inspector = staff.FirstOrDefault(x => x.IsActive);
        if (inspector != null && cement.ReferencePrice > 0)
        {
            var scenarios = new[]
            {
                (PriceFactor: .96m, Received: 100m, Rejected: 0m, LateDays: 0, Service: 95),
                (PriceFactor: 1.00m, Received: 95m, Rejected: 5m, LateDays: 2, Service: 82),
                (PriceFactor: 1.04m, Received: 90m, Rejected: 10m, LateDays: 1, Service: 74)
            };
            var comparisonSuppliers = suppliers.Take(scenarios.Length).ToList();
            for (var i = 0; i < comparisonSuppliers.Count; i++)
            {
                var code = $"DEMO-CRITERIA-{i + 1:000}";
                if (await db.PurchaseOrders.AnyAsync(x => x.Code == code)) continue;

                var scenario = scenarios[i];
                var expectedDate = DateTime.Today.AddDays(-5);
                var order = new PurchaseOrder
                {
                    Code = code,
                    SupplierId = comparisonSuppliers[i].Id,
                    MaterialId = cement.Id,
                    Quantity = 100,
                    ReceivedQuantity = scenario.Received,
                    UnitPrice = Math.Max(.01m, Math.Round(cement.ReferencePrice * scenario.PriceFactor, 2)),
                    OrderDate = expectedDate.AddDays(-4),
                    ExpectedDate = expectedDate,
                    DeliveredDate = expectedDate.AddDays(scenario.LateDays),
                    Status = scenario.LateDays == 0 ? "Đã giao" : "Giao trễ",
                    Quality = scenario.Rejected == 0 ? "Đạt yêu cầu" : "Không đạt",
                    Note = "DỮ LIỆU MẪU: so sánh giá và đánh giá kết quả giao hàng."
                };
                db.QualityInspections.Add(new QualityInspection
                {
                    Code = $"KTCL-TC-DEMO-{i + 1:000}",
                    PurchaseOrder = order,
                    MaterialId = cement.Id,
                    QuantityReceived = scenario.Received,
                    AcceptedQuantity = scenario.Received - scenario.Rejected,
                    RejectedQuantity = scenario.Rejected,
                    Outcome = scenario.Rejected == 0 ? "Đạt" : "Đạt một phần",
                    DefectDescription = scenario.Rejected == 0 ? "Mẫu: vật liệu đạt quy cách." : "Mẫu: một phần vật liệu sai quy cách.",
                    ServiceRating = scenario.Service,
                    InspectorId = inspector.Id,
                    InspectedAt = order.DeliveredDate.Value
                });
            }
            await db.SaveChangesAsync();
        }

        for (var i = 0; i < 4; i++)
        {
            var code = $"HD-DEMO-{i + 1:0000}";
            if (await db.SupplierContracts.AnyAsync(x => x.Code == code)) continue;
            var today = DateTime.Today;
            var starts = today.AddMonths(-2);
            var end = i switch { 0 => today.AddMonths(6), 1 => today.AddDays(15), 2 => today.AddDays(-30), _ => today.AddMonths(4) };
            var contract = new SupplierContract { Code = code,
                Name = i switch { 0 => "Hợp đồng mẫu cung cấp xi măng", 1 => "Hợp đồng mẫu sắp hết hạn",
                    2 => "Hợp đồng mẫu đã hết hạn", _ => "Hợp đồng mẫu đã thanh lý" },
                SupplierId = suppliers[i % suppliers.Count].Id, SignedDate = starts, StartDate = starts, EndDate = end,
                Value = 75000000 + i * 10000000, PaymentTerms = "Dữ liệu mẫu: chuyển khoản sau nghiệm thu; thay bằng điều khoản đã ký.",
                Status = i == 3 ? "\u0110\u00e3 thanh l\u00fd" : i == 2 ? "Hết hạn" : i == 1 ? "Sắp hết hạn" : "Đang hiệu lực",
                UpdatedAt = DateTime.Now };
            db.SupplierContracts.Add(contract);
            await db.SaveChangesAsync();
            db.ContractChangeLogs.Add(new ContractChangeLog { ContractId = contract.Id, Action = "Tạo dữ liệu mẫu",
                Details = "Bản ghi mẫu liên kết nhà cung cấp; không có tệp hợp đồng thật.", ChangedBy = "DEMO-SEED" });
        }
        var terminatedSample = await db.SupplierContracts.FirstOrDefaultAsync(x => x.Code == "HD-DEMO-0004");
        if (terminatedSample != null && terminatedSample.Status != "\u0110\u00e3 thanh l\u00fd")
        { terminatedSample.Status = "\u0110\u00e3 thanh l\u00fd"; terminatedSample.UpdatedAt = DateTime.Now; }
        await db.SaveChangesAsync();

        var sampleRequests = new[]
        {
            ("YC-DEMO-0001", "Chờ phê duyệt", 0, "Kho vật liệu sắp hết, cần bổ sung cho kế hoạch thi công.", (string?)null),
            ("YC-DEMO-0002", "Đã phê duyệt", 1, "Bổ sung vật liệu phục vụ công trình đang triển khai.", (string?)null),
            ("YC-DEMO-0003", "Đã từ chối", 2, "Đề xuất mua thêm vật liệu.", "Số lượng mua vượt nhu cầu hiện tại."),
            ("YC-DEMO-0004", "Chờ phê duyệt", 3, "Dự phòng tồn kho tháng tới.", (string?)null),
            ("YC-DEMO-0005", "Đã phê duyệt", 4, "Bổ sung theo lịch dự kiến.", (string?)null)
        };
        for (var i = 0; i < sampleRequests.Length; i++)
        {
            var spec = sampleRequests[i];
            if (await db.PurchaseRequests.AnyAsync(x => x.Code == spec.Item1)) continue;
            var material = materials[i % materials.Count];
            var requester = staff.Count == 0 ? admin : staff[i % staff.Count];
            var status = spec.Item2 switch { "Chờ phê duyệt" => "Chờ phê duyệt", "Đã phê duyệt" => "Đã phê duyệt", _ => "Đã từ chối" };
            db.PurchaseRequests.Add(new PurchaseRequest { Code = spec.Item1, MaterialId = material.Id,
                MaterialName = material.Name, MaterialGroup = material.Group, Unit = material.Unit,
                Quantity = 20 + 10 * i, Reason = "DỮ LIỆU MẪU: " + spec.Item4,
                SuggestedSupplierId = suppliers[i % suppliers.Count].Id, EstimatedUnitPrice = material.ReferencePrice,
                Status = status, RequestedById = requester.Id, RequestedAt = DateTime.Now.AddDays(-i - 1),
                ReviewedById = status == "Chờ phê duyệt" ? null : admin.Id,
                ReviewedAt = status == "Chờ phê duyệt" ? null : DateTime.Now.AddDays(-i),
                RejectionReason = spec.Item5 });
        }
        await db.SaveChangesAsync();

        var demoAdminNotifications = new (string Key, string Title, string Message, string Severity, string Url)[]
        {
            ("late-order", "Đơn hàng cần theo dõi", "Đơn chưa có ngày giao thực tế; kiểm tra lịch giao nhận.", "Cao", "/Management/Deliveries"),
            ("late-rate", "Theo dõi tiến độ nhà cung cấp", "Mở báo cáo đánh giá để xem lịch sử giao trễ từ đơn hàng.", "Vừa", "/Management/Evaluations"),
            ("quality", "Phiếu kiểm tra chất lượng mẫu", "Có phiếu mẫu ghi nhận vật liệu không đạt/đạt một phần.", "Cao", "/Features/Inspections"),
            ("request-pending", "Yêu cầu mua chờ phê duyệt", "Có yêu cầu mẫu đang chờ Admin xử lý.", "Vừa", "/Features/Requests"),
            ("contract-expiring", "Hợp đồng sắp hết hạn", "Mẫu HD-DEMO-0002 còn 15 ngày theo dõi hạn.", "Cao", "/Features/Contracts"),
            ("supplier-score", "Bảng điểm nhà cung cấp", "Điểm hiện tại được tính từ đơn hàng, giao nhận và phiếu kiểm tra.", "Thông tin", "/Management/Evaluations"),
            ("request-rejected", "Yêu cầu mua đã từ chối", "Mẫu YC-DEMO-0003 có lý do từ chối trong danh sách.", "Vừa", "/Features/Requests"),
            ("user-suspended", "Tài khoản mẫu đang tạm ngưng", "Mở quản lý tài khoản để xem lý do và thử kích hoạt lại.", "Cao", "/Account/Users")
        };
        var notificationUsers = await db.Users.Where(x => x.IsActive).ToListAsync();
        foreach (var recipient in notificationUsers)
        foreach (var n in demoAdminNotifications)
            if (!await db.SystemNotifications.AnyAsync(x => x.UserId == recipient.Id && x.NotificationKey == "DEMO:" + n.Key))
                db.SystemNotifications.Add(new SystemNotification { UserId = recipient.Id, NotificationKey = "DEMO:" + n.Key,
                    Title = n.Title, Message = n.Message, Severity = n.Severity,
                    TargetUrl = recipient.Role == "Admin" || n.Url != "/Account/Users" ? n.Url : "/Features/Notifications",
                    CreatedAt = DateTime.Now.AddMinutes(-demoAdminNotifications.Length) });

        var periodStart = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        var scores = await SupplierScores.Get(db);
        foreach (var score in scores.Where(x => x.Total.HasValue))
            if (!await db.SupplierEvaluationSnapshots.AnyAsync(x => x.SupplierId == score.Supplier.Id && x.SavedBy == "DEMO-SEED" && x.PeriodStart == periodStart))
                db.SupplierEvaluationSnapshots.Add(new SupplierEvaluationSnapshot { SupplierId = score.Supplier.Id,
                    MaterialGroup = "Tất cả", PeriodStart = periodStart, PeriodEnd = DateTime.Today,
                    TotalScore = (decimal)score.Total!.Value, SavedBy = "DEMO-SEED",
                    CriteriaJson = System.Text.Json.JsonSerializer.Serialize(new { score.Price, score.Quality, score.OnTime, score.Quantity, score.Service }) });
        await db.SaveChangesAsync();
    }
}
