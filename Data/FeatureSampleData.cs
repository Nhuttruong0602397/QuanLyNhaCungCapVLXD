using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using QuanLyNhaCungCapVLXD.Controllers;
using QuanLyNhaCungCapVLXD.Models;

namespace QuanLyNhaCungCapVLXD.Data;

public static class FeatureSampleData
{
    public static async Task InitializeAsync(AppDbContext db, IPasswordHasher<AppUser> hasher)
    {
        if (await db.Users.AnyAsync() || await db.Suppliers.AnyAsync() || await db.Materials.AnyAsync()) return;

        await using var transaction = await db.Database.BeginTransactionAsync();
        var today = DateTime.Today;
        var admin = User("admin", "Quản trị viên", "Admin", "admin123");
        var buyer = User("nhanvien", "Nguyễn Văn An", "Nhân viên", "123456");
        var inspector = User("nhanvien02", "Trần Thu Hà", "Nhân viên", "Demo@12345");
        var guest = User("khach", "Khách tham quan", "Khách", "Khach@12345");
        db.Users.AddRange(admin, buyer, inspector, guest);

        var suppliers = new[]
        {
            Supplier("NCC001", "VLXD Hải Phát", "TP. Hồ Chí Minh", "Nguyễn Minh Hải", "haiphat"),
            Supplier("NCC002", "VLXD An Phú", "Bình Dương", "Phạm Hoàng An", "anphu"),
            Supplier("NCC003", "Xi măng Bỉm Sơn", "Thanh Hóa", "Lê Thị Mai", "bimson"),
            Supplier("NCC004", "Đá Đông Nam", "Đồng Nai", "Trần Quốc Nam", "dongnam"),
            Supplier("NCC005", "VLXD Tân Thành", "Bà Rịa - Vũng Tàu", "Trần Hoài Nam", "tanthanh"),
            Supplier("NCC006", "VLXD Bình Minh", "Bình Dương", "Lê Thu Bình", "binhminh")
        };
        db.Suppliers.AddRange(suppliers);

        var cement = Material("Xi măng PCB40", "Xi măng", "bao", 91000);
        var stone = Material("Đá 1x2", "Cát đá", "m³", 338000);
        var sand = Material("Cát xây dựng", "Cát đá", "m³", 275000);
        var steel = Material("Thép D16", "Sắt thép", "kg", 17500);
        var brick = Material("Gạch tuynel", "Gạch xây dựng", "viên", 1800);
        db.Materials.AddRange(cement, stone, sand, steel, brick);
        db.MaterialGroups.AddRange(new[]
        {
            cement.Group, stone.Group, steel.Group, brick.Group
        }.Select(group => new MaterialGroup { Name = group, Description = "Nhóm vật liệu trong danh mục đồ án." }));

        db.EvaluationCriteria.AddRange(
            Criterion("PRICE", "Giá cả vật liệu", 30, "So sánh đơn giá của cùng vật liệu và đơn vị tính."),
            Criterion("QUALITY", "Chất lượng vật liệu", 30, "Tỷ lệ số lượng đạt trên số lượng đã kiểm tra."),
            Criterion("ONTIME", "Tiến độ giao hàng", 25, "Tỷ lệ đơn giao đúng hoặc trước hạn."),
            Criterion("QUANTITY", "Đáp ứng số lượng", 10, "Tỷ lệ số lượng thực nhận so với số đặt."),
            Criterion("SERVICE", "Dịch vụ", 5, "Điểm dịch vụ ghi trên phiếu kiểm tra."));
        await db.SaveChangesAsync();

        var cementHaiPhat = Order(1, suppliers[0], cement, 100, 91000, -22, -17);
        var cementAnPhu = Order(2, suppliers[1], cement, 100, 87000, -21, -15);
        var cementBimSon = Order(3, suppliers[2], cement, 100, 94000, -19, -14);
        var stoneDongNam = Order(4, suppliers[3], stone, 16, 338000, -16, -11);
        var stoneTanThanh = Order(5, suppliers[4], stone, 16, 326000, -14, -9);
        var stoneBinhMinh = Order(6, suppliers[5], stone, 16, 349000, -9, 3);
        var incomingCement = Order(7, suppliers[0], cement, 60, 91500, -3, 2);
        var pendingStone = Order(8, suppliers[3], stone, 10, 340000, -2, 8);
        var steelLine = Extra(cementHaiPhat, steel, 100, 17200);
        var sandLine = Extra(stoneDongNam, sand, 5, 278000);
        var brickLine = Extra(stoneTanThanh, brick, 200, 1850);
        incomingCement.Status = "Đang giao";
        db.PurchaseOrders.AddRange(cementHaiPhat, cementAnPhu, cementBimSon, stoneDongNam,
            stoneTanThanh, stoneBinhMinh, incomingCement, pendingStone);
        await db.SaveChangesAsync();

        var orders = new[] { cementHaiPhat, cementAnPhu, cementBimSon, stoneDongNam, stoneTanThanh, stoneBinhMinh };
        db.DeliveryScheduleChanges.AddRange(
            Schedule(cementAnPhu, -17, -15, -19, "Nhà cung cấp dời xe sang chuyến sau."),
            Schedule(stoneBinhMinh, -4, 3, -6, "Chia hai đợt nhận để sắp xếp bãi chứa."),
            Schedule(incomingCement, 1, 2, -1, "Kho đổi ca tiếp nhận."));

        var xiHaiPhatFirst = Lot(cement, "XM-HP-01", 60, -19, certificate: "COA-HP-01");
        var xiHaiPhatSecond = Lot(cement, "XM-HP-02", 40, -17);
        var xiAnPhu = Lot(cement, "XM-AP-01", 100, -15, certificate: "COA-AP-01");
        var xiBimSon = Lot(cement, "XM-BS-01", 100, -13);
        var daDongNam = Lot(stone, "DA-DN-01", 16, -11, certificate: "COA-DN-01");
        var daTanThanh = Lot(stone, "DA-TT-01", 16, -9);
        var daBinhMinh = Lot(stone, "DA-BM-01", 12, -5);
        Batch(cementHaiPhat, -19, "PG-MAU-001", xiHaiPhatFirst);
        Batch(cementHaiPhat, -17, "PG-MAU-002", xiHaiPhatSecond, Lot(steel, "THEP-HP-01", 100, -17, steelLine.Id));
        Batch(cementAnPhu, -15, "PG-MAU-003", xiAnPhu);
        Batch(cementBimSon, -13, "PG-MAU-004", xiBimSon);
        Batch(stoneDongNam, -11, "PG-MAU-005", daDongNam, Lot(sand, "CAT-DN-01", 5, -11, sandLine.Id));
        Batch(stoneTanThanh, -9, "PG-MAU-006", daTanThanh, Lot(brick, "GACH-TT-01", 200, -9, brickLine.Id));
        Batch(stoneBinhMinh, -5, "PG-MAU-007", daBinhMinh);

        var inspections = new[]
        {
            Inspection(cementHaiPhat, xiHaiPhatFirst, 1, 60, 95, ""),
            Inspection(cementHaiPhat, xiHaiPhatSecond, 2, 40, 95, ""),
            Inspection(cementAnPhu, xiAnPhu, 3, 95, 90, "Năm bao rách hoặc bị ẩm."),
            Inspection(cementBimSon, xiBimSon, 4, 98, 88, "Hai bao không đạt kiểm tra bao bì."),
            Inspection(stoneDongNam, daDongNam, 5, 15, 90, "Một mét khối lẫn hạt ngoài quy cách."),
            Inspection(stoneTanThanh, daTanThanh, 6, 14, 83, "Hai mét khối không đạt quy cách sàng."),
            Inspection(stoneBinhMinh, daBinhMinh, 7, 12, 94, "")
        };
        db.QualityInspections.AddRange(inspections);
        foreach (var order in orders)
            order.Quality = inspections.Any(x => x.PurchaseOrder == order && x.RejectedQuantity > 0)
                ? "Không đạt" : "Đạt yêu cầu";

        db.PurchaseInvoices.AddRange(
            Invoice(cementHaiPhat, "HDON-MAU-001", -16, 100, new PurchaseInvoiceLine { PurchaseOrderLineId = steelLine.Id, Quantity = 100 }),
            Invoice(cementAnPhu, "HDON-MAU-002", -14, 102),
            Invoice(stoneBinhMinh, "HDON-MAU-003", -4, 16));
        db.MaterialReturns.AddRange(
            Return(inspections[2], 5, -14, "Đổi năm bao rách hoặc ẩm."),
            Return(inspections[3], 2, -12, "Trả hai bao lỗi bao bì.", -11),
            Return(inspections[5], 2, -8, "Đổi phần đá không đúng quy cách.", -7, -5));

        db.PurchaseRequests.AddRange(
            Request(1, cement, suppliers[0], buyer, 100, -25, "Đã phê duyệt", "Mua xi măng cho đợt đổ bê tông.", cementHaiPhat.Id),
            Request(2, stone, suppliers[5], inspector, 8, -3, "Đã phê duyệt", "Mua đá cho phần nền tiếp theo."),
            Request(3, sand, suppliers[3], buyer, 6, -1, "Chờ phê duyệt", "Dự trù cát trát tường."),
            Request(4, steel, suppliers[0], inspector, 300, -6, "Đã từ chối", "Tăng dự trữ thép cho tháng tới.",
                rejection: "Kho vẫn còn đủ thép cho kế hoạch hiện tại."));

        db.SupplierContracts.AddRange(
            Contract(1, suppliers[0], "Cung cấp xi măng PCB40", -45, 150, 95000000),
            Contract(2, suppliers[3], "Cung cấp đá xây dựng", -60, 21, 62000000),
            Contract(3, suppliers[4], "Cung cấp đá và gạch", -110, -12, 48000000));
        db.SupplierDocuments.AddRange(
            Document(suppliers[0], "Giấy phép", "Giấy phép kinh doanh Hải Phát", "GP-HP-01", 180),
            Document(suppliers[1], "Chứng nhận", "Chứng nhận chất lượng An Phú", "CN-AP-01", 14),
            Document(suppliers[3], "Giấy phép", "Giấy phép khai thác Đông Nam", "GP-DN-01", -6),
            Document(suppliers[5], "Tài liệu khác", "Hồ sơ năng lực Bình Minh", "HS-BM-01", null));

        db.UserActivityLogs.AddRange(
            Activity(admin, "Khởi tạo tài khoản", "Tài khoản quản trị đồ án."),
            Activity(buyer, "Khởi tạo tài khoản", "Nhân viên lập yêu cầu và đơn mua."),
            Activity(inspector, "Khởi tạo tài khoản", "Nhân viên giao nhận và nghiệm thu."),
            Activity(guest, "Khởi tạo tài khoản", "Khách xem danh mục."));
        await db.SaveChangesAsync();

        var periodStart = today.AddDays(-30);
        var scores = await SupplierScores.Get(db, from: periodStart, to: today);
        db.SupplierEvaluationSnapshots.AddRange(scores.Where(x => x.Total.HasValue).Take(3)
            .Select(score => new SupplierEvaluationSnapshot
            {
                SupplierId = score.Supplier.Id, MaterialGroup = "Tất cả", PeriodStart = periodStart, PeriodEnd = today,
                TotalScore = (decimal)score.Total!.Value, SavedBy = admin.Username,
                CriteriaJson = JsonSerializer.Serialize(new { score.Price, score.Quality, score.OnTime, score.Quantity, score.Service })
            }));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        AppUser User(string username, string displayName, string role, string password)
        {
            var user = new AppUser { Username = username, DisplayName = displayName, Role = role };
            user.PasswordHash = hasher.HashPassword(user, password);
            return user;
        }

        PurchaseOrder Order(int number, Supplier supplier, Material material, decimal quantity, decimal price, int ordered, int expected) =>
            new() { Code = $"DMH-MAU-{number:000}", Supplier = supplier, Material = material, Quantity = quantity,
                UnitPrice = price, OrderDate = today.AddDays(ordered), ExpectedDate = today.AddDays(expected),
                Note = "Đơn mua mẫu cho luồng thực hành của đồ án." };

        DeliveryScheduleChange Schedule(PurchaseOrder order, int previous, int next, int changed, string reason) =>
            new() { PurchaseOrder = order, PreviousDate = today.AddDays(previous), NewDate = today.AddDays(next),
                Reason = reason, ChangedBy = buyer.Username, ChangedAt = today.AddDays(changed).AddHours(9) };

        DeliveryLot Lot(Material material, string code, decimal quantity, int received, int? lineId = null, string? certificate = null) =>
            new() { Material = material, PurchaseOrderLineId = lineId, LotCode = code, Quantity = quantity,
                ManufacturedDate = today.AddDays(received - 10), CertificateNumber = certificate ?? "",
                Certificate = certificate == null ? null : SamplePdf(certificate) };

        void Batch(PurchaseOrder order, int day, string note, params DeliveryLot[] lots)
        {
            var received = today.AddDays(day);
            db.DeliveryBatches.Add(new DeliveryBatch { PurchaseOrder = order, ReceivedDate = received,
                DeliveryNoteNumber = note, Lots = lots.ToList() });
            foreach (var lot in lots)
            {
                if (lot.PurchaseOrderLineId is int lineId)
                    order.AdditionalLines.Single(line => line.Id == lineId).ReceivedQuantity += lot.Quantity;
                else
                    order.ReceivedQuantity += lot.Quantity;
            }

            var complete = order.ReceivedQuantity >= order.Quantity
                && order.AdditionalLines.All(line => line.ReceivedQuantity >= line.Quantity);
            order.DeliveredDate = complete ? received : null;
            order.Status = !complete ? "Đang giao" : received > order.ExpectedDate ? "Giao trễ" : "Đã giao";
        }

        QualityInspection Inspection(PurchaseOrder order, DeliveryLot lot, int number, decimal accepted,
            int service, string defects)
        {
            var rejected = lot.Quantity - accepted;
            return new QualityInspection { Code = $"KTCL-MAU-{number:000}", PurchaseOrder = order, DeliveryLot = lot,
                Material = lot.Material, Inspector = inspector, QuantityReceived = lot.Quantity,
                AcceptedQuantity = accepted, RejectedQuantity = rejected, Outcome = rejected == 0 ? "Đạt" : "Đạt một phần",
                ServiceRating = service, DefectDescription = defects, InspectedAt = lot.ManufacturedDate!.Value.AddDays(10).AddHours(14) };
        }

        PurchaseInvoice Invoice(PurchaseOrder order, string number, int day, decimal quantity, params PurchaseInvoiceLine[] additional) =>
            new() { PurchaseOrder = order, Number = number, IssuedDate = today.AddDays(day),
                Lines = [new PurchaseInvoiceLine { Quantity = quantity }, .. additional] };

        MaterialReturn Return(QualityInspection inspection, decimal quantity, int created, string reason,
            int? received = null, int? replacement = null) =>
            new() { QualityInspection = inspection, Quantity = quantity, Reason = reason, CreatedAt = today.AddDays(created),
                SupplierReceivedDate = received.HasValue ? today.AddDays(received.Value) : null,
                ReplacementDate = replacement.HasValue ? today.AddDays(replacement.Value) : null,
                ReceivedNote = received.HasValue ? "Nhà cung cấp đã ký nhận hàng lỗi." : null,
                ReplacementNote = replacement.HasValue ? "Đã xác nhận đủ số lượng giao bù." : null };

        PurchaseRequest Request(int number, Material material, Supplier supplier, AppUser requester,
            decimal quantity, int day, string status, string reason, int? orderId = null, string? rejection = null) =>
            new() { Code = $"YC-MAU-{number:000}", Material = material, MaterialName = material.Name,
                MaterialGroup = material.Group, Unit = material.Unit, Quantity = quantity, SuggestedSupplier = supplier,
                EstimatedUnitPrice = material.ReferencePrice, Reason = reason, Status = status, RequestedBy = requester,
                RequestedAt = today.AddDays(day), ReviewedBy = status == "Chờ phê duyệt" ? null : admin,
                ReviewedAt = status == "Chờ phê duyệt" ? null : today.AddDays(day + 1),
                PurchaseOrderId = orderId, RejectionReason = rejection };

        SupplierContract Contract(int number, Supplier supplier, string name, int start, int end, decimal value) =>
            new() { Code = $"HD-MAU-{number:000}", Name = name, Supplier = supplier,
                SignedDate = today.AddDays(start), StartDate = today.AddDays(start), EndDate = today.AddDays(end),
                Value = value, PaymentTerms = "Đối chiếu đủ chứng từ trước khi thanh toán.",
                Status = end < 0 ? "Hết hạn" : end <= 30 ? "Sắp hết hạn" : "Đang hiệu lực",
                UpdatedAt = today.AddDays(start),
                Changes = [new ContractChangeLog { Action = "Tạo hợp đồng", Details = "Lưu thông tin hợp đồng mẫu.",
                    ChangedBy = admin.Username, ChangedAt = today.AddDays(start) }] };

        SupplierDocument Document(Supplier supplier, string category, string title, string number, int? expires) =>
            new() { Supplier = supplier, Category = category, Title = title, Number = number,
                ExpiresOn = expires.HasValue ? today.AddDays(expires.Value) : null, Attachment = SamplePdf(number) };

        UserActivityLog Activity(AppUser user, string action, string details) => new()
            { SubjectUser = user, Action = action, Details = details, Actor = admin.Username, OccurredAt = today.AddDays(-27) };
    }

    public static async Task AddCatalogComparisonsAsync(AppDbContext db)
    {
        if (!await db.PurchaseOrders.AnyAsync(order => order.Code == "DMH-MAU-001")) return;

        var names = new[] { "Cát xây dựng", "Thép D16", "Gạch tuynel" };
        var materials = await db.Materials.Where(material => names.Contains(material.Name)).ToListAsync();
        var suppliers = await db.Suppliers.Where(supplier => supplier.Code == "NCC001" || supplier.Code == "NCC005")
            .ToDictionaryAsync(supplier => supplier.Code);
        var inspector = await db.Users.FirstOrDefaultAsync(user => user.Username == "nhanvien02" && user.IsActive);
        if (materials.Count != names.Length || suppliers.Count != 2 || inspector == null) return;

        var values = new[]
        {
            (Code: "DMH-MAU-009", Supplier: "NCC001", Age: 4, Prices: new[] { 274000m, 17000m, 1890m }, Accepted: new[] { 12m, 120m, 280m }),
            (Code: "DMH-MAU-010", Supplier: "NCC005", Age: 3, Prices: new[] { 268000m, 17800m, 1780m }, Accepted: new[] { 11m, 116m, 300m })
        };
        var quantities = new[] { 12m, 120m, 300m };

        foreach (var sample in values)
        {
            if (await db.PurchaseOrders.AnyAsync(order => order.Code == sample.Code)) continue;
            var delivered = DateTime.Today.AddDays(-sample.Age);
            var materialsByOrder = names.Select(name => materials.Single(material => material.Name == name)).ToArray();
            var order = new PurchaseOrder
            {
                Code = sample.Code, Supplier = suppliers[sample.Supplier], Material = materialsByOrder[0],
                Quantity = quantities[0], ReceivedQuantity = quantities[0], UnitPrice = sample.Prices[0],
                OrderDate = delivered.AddDays(-3), ExpectedDate = delivered, DeliveredDate = delivered,
                Status = "Đã giao", Quality = "Không đạt", Note = "Đơn mẫu để so sánh cát, thép và gạch."
            };
            var batch = new DeliveryBatch { PurchaseOrder = order, ReceivedDate = delivered,
                DeliveryNoteNumber = $"PG-{sample.Code}" };
            for (var index = 0; index < materialsByOrder.Length; index++)
            {
                var material = materialsByOrder[index];
                PurchaseOrderLine? additional = null;
                if (index > 0)
                {
                    additional = Extra(order, material, quantities[index], sample.Prices[index]);
                    additional.ReceivedQuantity = quantities[index];
                }
                var lot = new DeliveryLot
                {
                    Material = material, PurchaseOrderLine = additional, LotCode = $"{sample.Code}-L{index + 1}",
                    Quantity = quantities[index], ManufacturedDate = delivered.AddDays(-10)
                };
                batch.Lots.Add(lot);
                var rejected = quantities[index] - sample.Accepted[index];
                db.QualityInspections.Add(new QualityInspection
                {
                    Code = $"KT-{sample.Code}-{index + 1}", PurchaseOrder = order, PurchaseOrderLine = additional,
                    DeliveryLot = lot, Material = material, Inspector = inspector, QuantityReceived = quantities[index],
                    AcceptedQuantity = sample.Accepted[index], RejectedQuantity = rejected,
                    Outcome = rejected == 0 ? "Đạt" : "Đạt một phần",
                    DefectDescription = rejected == 0 ? "" : "Lô mẫu có phần sai quy cách khi nghiệm thu.",
                    ServiceRating = 90, InspectedAt = delivered.AddHours(13)
                });
            }
            db.DeliveryBatches.Add(batch);
        }

        await db.SaveChangesAsync();
    }

    private static Supplier Supplier(string code, string name, string address, string contact, string alias) =>
        new() { Code = code, Name = name, Address = address, Contact = contact, Email = $"{alias}@example.local" };

    private static Material Material(string name, string group, string unit, decimal price) =>
        new() { Name = name, Group = group, Unit = unit, ReferencePrice = price };

    private static EvaluationCriterion Criterion(string code, string name, decimal weight, string description) =>
        new() { Code = code, Name = name, Weight = weight, Description = description };

    private static PurchaseOrderLine Extra(PurchaseOrder order, Material material, decimal quantity, decimal price)
    {
        var line = new PurchaseOrderLine { Material = material, Quantity = quantity, UnitPrice = price };
        order.AdditionalLines.Add(line);
        return line;
    }

    private static WorkflowAttachment SamplePdf(string reference)
    {
        var body = $"BT /F1 16 Tf 48 790 Td (Sample document: {reference}) Tj ET";
        var objects = new[]
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Count 1 /Kids [3 0 R] >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>",
            $"<< /Length {body.Length} >>\nstream\n{body}\nendstream",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"
        };
        var pdf = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (var i = 0; i < objects.Length; i++)
        {
            offsets.Add(pdf.Length);
            pdf.Append($"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }
        var xref = pdf.Length;
        pdf.Append($"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets)
            pdf.Append(offset.ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        pdf.Append($"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return new WorkflowAttachment { FileName = $"{reference}-mau.pdf", ContentType = "application/pdf",
            Content = Encoding.ASCII.GetBytes(pdf.ToString()) };
    }
}
