using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QuanLyNhaCungCapVLXD.Data;
using QuanLyNhaCungCapVLXD.Models;

namespace QuanLyNhaCungCapVLXD.Controllers;

[Authorize(Roles = "Admin,Nhân viên")]
[AutoValidateAntiforgeryToken]
public class OperationsController(AppDbContext db) : Controller
{
    private const decimal MaxQuantity = 9999999999999999.99m;
    private static readonly string[] DocumentCategories = ["Giấy phép", "Chứng nhận", "Tài liệu khác"];

    [HttpGet]
    public async Task<IActionResult> OrderTracking(int id)
    {
        var order = await db.PurchaseOrders.AsNoTracking().Include(x => x.Supplier).Include(x => x.Material)
            .Include(x => x.AdditionalLines).ThenInclude(x => x.Material).SingleOrDefaultAsync(x => x.Id == id);
        if (order == null) return NotFound();
        var schedule = await db.DeliveryScheduleChanges.AsNoTracking().Where(x => x.PurchaseOrderId == id)
            .OrderByDescending(x => x.Id).ToListAsync();
        var batches = await db.DeliveryBatches.AsNoTracking().Where(x => x.PurchaseOrderId == id)
            .Include(x => x.Lots).ThenInclude(x => x.Material)
            .OrderByDescending(x => x.ReceivedDate).ThenByDescending(x => x.Id).ToListAsync();
        if (User.IsInRole("Nhân viên"))
        {
            var employeeId = int.Parse(User.FindFirst("UserId")!.Value);
            var assignedIds = batches.SelectMany(batch => batch.Lots).Where(lot => lot.AssignedEmployeeId.HasValue)
                .Select(lot => lot.AssignedEmployeeId!.Value).Distinct().ToList();
            ViewBag.OtherAssigneeIds = (await db.ActiveEmployees.Where(employee => employee.Id != employeeId
                    && assignedIds.Contains(employee.Id)).Select(employee => employee.Id).ToListAsync()).ToHashSet();
        }
        var invoices = await db.PurchaseInvoices.AsNoTracking().Where(x => x.PurchaseOrderId == id)
            .Include(x => x.Lines).OrderByDescending(x => x.IssuedDate).ThenByDescending(x => x.Id).ToListAsync();
        var inspections = await db.QualityInspections.AsNoTracking().Where(x => x.PurchaseOrderId == id)
            .Include(x => x.Material).OrderByDescending(x => x.InspectedAt).ToListAsync();
        var returns = await db.MaterialReturns.AsNoTracking().Where(x => x.QualityInspection!.PurchaseOrderId == id)
            .Include(x => x.QualityInspection).ThenInclude(x => x!.Material).OrderByDescending(x => x.Id).ToListAsync();
        var billed = invoices.SelectMany(x => x.Lines).GroupBy(x => x.PurchaseOrderLineId ?? 0)
            .ToDictionary(group => group.Key, group => group.Sum(x => x.Quantity));
        var lines = new List<OrderProgressLine> { new(0, order.Material!.Name, order.Material.Unit, order.Quantity,
            order.ReceivedQuantity, billed.GetValueOrDefault(0)) };
        lines.AddRange(order.AdditionalLines.OrderBy(x => x.Id).Select(x => new OrderProgressLine(x.Id,
            x.Material!.Name, x.Material.Unit, x.Quantity, x.ReceivedQuantity, billed.GetValueOrDefault(x.Id))));
        return View(new OrderTrackingView(order, lines, schedule, batches, invoices, inspections, returns));
    }

    [HttpPost]
    public async Task<IActionResult> Reschedule(int id, DateTime? newDate, string? reason)
    {
        reason = reason?.Trim();
        if (!ModelState.IsValid || !newDate.HasValue || string.IsNullOrEmpty(reason) || reason.Length > 500)
            return TrackingResult(id, "Hãy nhập ngày giao mới và lý do tối đa 500 ký tự.", error: true);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var order = await db.LockOrderAsync(id);
        if (order == null) return NotFound();
        if (order.Status == "Đã hủy" || (order.ReceivedQuantity >= order.Quantity
            && order.AdditionalLines.All(x => x.ReceivedQuantity >= x.Quantity)))
            return TrackingResult(id, "Chỉ đổi lịch cho đơn còn vật liệu cần giao.", error: true);
        if (newDate.Value.Date < order.OrderDate.Date || newDate.Value.Date == order.ExpectedDate.Date)
            return TrackingResult(id, "Ngày giao mới phải khác lịch hiện tại và từ ngày đặt trở đi.", error: true);

        db.DeliveryScheduleChanges.Add(new DeliveryScheduleChange
        {
            PurchaseOrderId = id, PreviousDate = order.ExpectedDate.Date, NewDate = newDate.Value.Date,
            Reason = reason, ChangedBy = User.Identity?.Name ?? ""
        });
        order.ExpectedDate = newDate.Value.Date;
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return TrackingResult(id, "Đã đổi lịch và lưu lịch sử thay đổi.");
    }

    [HttpPost]
    public async Task<IActionResult> Receive(int id, DateTime? receivedDate, string? deliveryNoteNumber, List<DeliveryLotInput> lines)
    {
        deliveryNoteNumber = deliveryNoteNumber?.Trim();
        var lots = lines.Where(line => line.Quantity.GetValueOrDefault() != 0 || !string.IsNullOrWhiteSpace(line.LotCode)
            || line.ManufacturedDate.HasValue || !string.IsNullOrWhiteSpace(line.CertificateNumber)
            || line.CertificateFile != null).ToList();
        if (!ModelState.IsValid || !receivedDate.HasValue || receivedDate.Value.Date > DateTime.Today
            || string.IsNullOrEmpty(deliveryNoteNumber) || deliveryNoteNumber.Length > 80 || lots.Count == 0)
            return TrackingResult(id, "Hãy nhập số phiếu giao, ngày nhận và ít nhất một lô vật liệu hợp lệ.", error: true);

        var batch = new DeliveryBatch { PurchaseOrderId = id, ReceivedDate = receivedDate.Value.Date,
            DeliveryNoteNumber = deliveryNoteNumber };
        foreach (var input in lots)
        {
            var code = input.LotCode?.Trim();
            var certificate = input.CertificateNumber?.Trim() ?? "";
            if (!IsQuantity(input.Quantity) || string.IsNullOrEmpty(code) || code.Length > 100
                || certificate.Length > 150 || input.ManufacturedDate?.Date > batch.ReceivedDate)
                return TrackingResult(id, "Mỗi lô cần mã lô, số lượng dương tối đa hai chữ số thập phân và ngày sản xuất không sau ngày nhận.", error: true);

            var attachment = await ReadAttachment(input.CertificateFile);
            if (input.CertificateFile != null && attachment == null)
                return TrackingResult(id, "Chứng nhận đính kèm phải là PDF, JPG hoặc PNG hợp lệ, tối đa 5 MB.", error: true);

            batch.Lots.Add(new DeliveryLot { PurchaseOrderLineId = input.LineKey == 0 ? null : input.LineKey,
                Quantity = input.Quantity!.Value, LotCode = code, ManufacturedDate = input.ManufacturedDate?.Date,
                CertificateNumber = certificate, Certificate = attachment });
        }

        await using var transaction = await db.Database.BeginTransactionAsync();
        var order = await db.LockOrderAsync(id);
        if (order == null) return NotFound();
        if (order.Status == "Đã hủy" || batch.ReceivedDate < order.OrderDate.Date)
            return TrackingResult(id, "Đơn đã hủy hoặc ngày giao trước ngày đặt.", error: true);
        if (await db.DeliveryBatches.AnyAsync(x => x.PurchaseOrderId == id && x.DeliveryNoteNumber == deliveryNoteNumber))
            return TrackingResult(id, "Số phiếu giao này đã được ghi nhận cho đơn.", error: true);

        var additional = order.AdditionalLines.ToDictionary(x => x.Id);
        foreach (var group in batch.Lots.GroupBy(lot => lot.PurchaseOrderLineId))
        {
            PurchaseOrderLine? line = null;
            if (group.Key.HasValue && !additional.TryGetValue(group.Key.Value, out line))
                return TrackingResult(id, "Có dòng vật liệu không thuộc đơn.", error: true);
            var received = group.Sum(lot => lot.Quantity);
            var remaining = (line?.Quantity ?? order.Quantity) - (line?.ReceivedQuantity ?? order.ReceivedQuantity);
            if (received > remaining)
                return TrackingResult(id, "Số lượng nhận của một dòng vượt quá số còn thiếu.", error: true);
            if (line == null) order.ReceivedQuantity += received;
            else line.ReceivedQuantity += received;
            foreach (var lot in group) lot.MaterialId = line?.MaterialId ?? order.MaterialId;
        }

        var completed = order.ReceivedQuantity >= order.Quantity
            && order.AdditionalLines.All(line => line.ReceivedQuantity >= line.Quantity);
        if (completed)
        {
            var lastBatch = await db.DeliveryBatches.Where(x => x.PurchaseOrderId == id).MaxAsync(x => (DateTime?)x.ReceivedDate);
            order.DeliveredDate = new[] { lastBatch, order.DeliveredDate, batch.ReceivedDate }.Max();
            order.Status = order.DeliveredDate!.Value.Date > order.ExpectedDate.Date ? "Giao trễ" : "Đã giao";
        }
        else
        {
            order.Status = "Đang giao";
        }

        db.DeliveryBatches.Add(batch);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return TrackingResult(id, "Đã lưu đợt giao và cập nhật số lượng còn thiếu.");
    }

    [HttpGet]
    public async Task<IActionResult> Lots(string? q)
    {
        var query = db.DeliveryLots.AsNoTracking().Include(x => x.Material)
            .Include(x => x.DeliveryBatch).ThenInclude(x => x!.PurchaseOrder).ThenInclude(x => x!.Supplier)
            .AsQueryable();
        if (!string.IsNullOrWhiteSpace(q))
        {
            q = q.Trim();
            query = query.Where(x => x.LotCode.Contains(q) || x.Material!.Name.Contains(q)
                || x.DeliveryBatch!.PurchaseOrder!.Code.Contains(q)
                || x.DeliveryBatch.PurchaseOrder.Supplier!.Name.Contains(q));
        }
        ViewBag.Q = q;
        return View(await query.OrderByDescending(x => x.DeliveryBatch!.ReceivedDate).ThenByDescending(x => x.Id)
            .Take(100).ToListAsync());
    }

    [HttpGet]
    public async Task<IActionResult> InspectLot(int id)
    {
        var lot = await db.DeliveryLots.AsNoTracking().Include(x => x.Material).Include(x => x.DeliveryBatch)
            .SingleOrDefaultAsync(x => x.Id == id);
        if (lot == null) return NotFound();
        if (User.IsInRole("Nhân viên") && !await db.CanHandleAsync(lot.AssignedEmployeeId, int.Parse(User.FindFirst("UserId")!.Value)))
            return Forbid();
        var inspected = await db.QualityInspections.Where(x => x.DeliveryLotId == id).SumAsync(x => x.QuantityReceived);
        return View(new LotInspectionView(lot, Math.Max(0, lot.Quantity - inspected)));
    }

    [HttpPost]
    public async Task<IActionResult> InspectLot(int id, string? inspectedQuantity, string? acceptedQuantity,
        int? serviceRating, string? defects)
    {
        var lot = await db.DeliveryLots.AsNoTracking().Include(x => x.DeliveryBatch).SingleOrDefaultAsync(x => x.Id == id);
        if (lot == null) return NotFound();
        defects = defects?.Trim() ?? "";
        if (!ModelState.IsValid
            || !decimal.TryParse(inspectedQuantity, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var inspected)
            || !decimal.TryParse(acceptedQuantity, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var accepted)
            || !IsQuantity(inspected) || accepted < 0 || accepted > inspected || Math.Round(accepted, 2) != accepted
            || serviceRating is < 0 or > 100 || defects.Length > 1000 || (accepted < inspected && defects.Length == 0))
        {
            TempData["Error"] = "Hãy kiểm tra số lượng, điểm dịch vụ và mô tả lỗi nếu có vật liệu không đạt.";
            return RedirectToAction(nameof(InspectLot), new { id });
        }

        var orderId = lot.DeliveryBatch!.PurchaseOrderId;
        await using var transaction = await db.Database.BeginTransactionAsync();
        var order = await db.LockOrderAsync(orderId);
        if (order == null) return NotFound();
        if (!int.TryParse(User.FindFirst("UserId")?.Value, out var inspectorId)) return Challenge();
        if (User.IsInRole("Nhân viên"))
        {
            var assignedEmployeeId = await db.DeliveryLots.Where(item => item.Id == id).Select(item => item.AssignedEmployeeId).SingleAsync();
            if (!await db.CanHandleAsync(assignedEmployeeId, inspectorId)) return Forbid();
        }
        var existing = await db.QualityInspections.Where(x => x.DeliveryLotId == id).SumAsync(x => x.QuantityReceived);
        if (order.Status == "Đã hủy" || existing + inspected > lot.Quantity)
        {
            TempData["Error"] = "Số lượng kiểm tra vượt phần còn lại của lô hoặc đơn đã hủy.";
            return RedirectToAction(nameof(InspectLot), new { id });
        }

        var rejected = inspected - accepted;
        var inspection = new QualityInspection
        {
            Code = "KTCL" + Guid.NewGuid().ToString("N")[..20], PurchaseOrderId = orderId, PurchaseOrderLineId = lot.PurchaseOrderLineId,
            DeliveryLotId = id, MaterialId = lot.MaterialId, QuantityReceived = inspected,
            AcceptedQuantity = accepted, RejectedQuantity = rejected,
            Outcome = rejected == 0 ? "Đạt" : accepted == 0 ? "Không đạt" : "Đạt một phần",
            InspectorId = inspectorId, DefectDescription = defects, ServiceRating = serviceRating, InspectedAt = DateTime.Now
        };
        var alreadyFailed = await db.QualityInspections.AnyAsync(x => x.PurchaseOrderId == orderId && x.RejectedQuantity > 0);
        order.Quality = rejected > 0 || alreadyFailed ? "Không đạt" : "Đạt yêu cầu";
        db.QualityInspections.Add(inspection);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        TempData["Success"] = "Đã lưu phiếu kiểm tra theo lô.";
        return RedirectToAction("InspectionDetails", "Features", new { id = inspection.Id });
    }

    [HttpPost]
    public async Task<IActionResult> AddInvoice(int id, string? number, DateTime? issuedDate, Dictionary<int, decimal?> quantity)
    {
        number = number?.Trim();
        var quantities = quantity.Where(x => x.Value.GetValueOrDefault() != 0).ToList();
        if (!ModelState.IsValid || string.IsNullOrEmpty(number) || number.Length > 80 || !issuedDate.HasValue
            || issuedDate.Value.Date > DateTime.Today || quantities.Count == 0 || quantities.Any(x => !IsQuantity(x.Value)))
            return TrackingResult(id, "Hãy nhập số hóa đơn, ngày hóa đơn và số lượng hợp lệ.", error: true);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var order = await db.LockOrderAsync(id);
        if (order == null) return NotFound();
        var lineIds = order.AdditionalLines.Select(x => x.Id).ToHashSet();
        if (order.Status == "Đã hủy" || quantities.Any(x => x.Key != 0 && !lineIds.Contains(x.Key)))
            return TrackingResult(id, "Đơn đã hủy hoặc hóa đơn có dòng không thuộc đơn.", error: true);
        if (await db.PurchaseInvoices.AnyAsync(x => x.PurchaseOrderId == id && x.Number == number))
            return TrackingResult(id, "Số hóa đơn này đã được ghi nhận cho đơn.", error: true);

        db.PurchaseInvoices.Add(new PurchaseInvoice { PurchaseOrderId = id, Number = number, IssuedDate = issuedDate.Value.Date,
            Lines = quantities.Select(x => new PurchaseInvoiceLine { PurchaseOrderLineId = x.Key == 0 ? null : x.Key,
                Quantity = x.Value!.Value }).ToList() });
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return TrackingResult(id, "Đã lưu hóa đơn. Kiểm tra các dòng chênh lệch trước khi thanh toán.");
    }

    [HttpPost]
    public async Task<IActionResult> AddReturn(int inspectionId, decimal? quantity, string? reason)
    {
        var orderId = await db.QualityInspections.Where(x => x.Id == inspectionId).Select(x => (int?)x.PurchaseOrderId)
            .SingleOrDefaultAsync();
        if (!orderId.HasValue) return NotFound();
        reason = reason?.Trim();
        if (!ModelState.IsValid || !IsQuantity(quantity) || string.IsNullOrEmpty(reason) || reason.Length > 500)
            return TrackingResult(orderId.Value, "Hãy nhập số lượng lỗi và lý do đổi trả hợp lệ.", error: true);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var order = await db.LockOrderAsync(orderId.Value);
        if (order == null) return NotFound();
        var inspection = await db.QualityInspections.FindAsync(inspectionId);
        if (inspection == null) return NotFound();
        var alreadyReturned = await db.MaterialReturns.Where(x => x.QualityInspectionId == inspectionId).SumAsync(x => x.Quantity);
        if (order.Status == "Đã hủy" || alreadyReturned + quantity!.Value > inspection.RejectedQuantity)
            return TrackingResult(order.Id, "Số lượng đổi trả vượt phần lỗi chưa lập phiếu hoặc đơn đã hủy.", error: true);

        db.MaterialReturns.Add(new MaterialReturn { QualityInspectionId = inspectionId, Quantity = quantity.Value, Reason = reason });
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return TrackingResult(order.Id, "Đã tạo phiếu đổi trả từ phiếu kiểm tra.");
    }

    [HttpPost]
    public async Task<IActionResult> ResolveReturn(int id, string? operation, DateTime? date, string? note)
    {
        var orderId = await db.MaterialReturns.Where(x => x.Id == id).Select(x => (int?)x.QualityInspection!.PurchaseOrderId)
            .SingleOrDefaultAsync();
        if (!orderId.HasValue) return NotFound();
        note = note?.Trim();
        if (!ModelState.IsValid || !date.HasValue || date.Value.Date > DateTime.Today
            || note?.Length > 500 || operation is not ("received" or "replacement"))
            return TrackingResult(orderId.Value, "Ngày hoặc nội dung xác nhận đổi trả không hợp lệ.", error: true);
        await using var transaction = await db.Database.BeginTransactionAsync();
        if (await db.LockOrderAsync(orderId.Value) == null) return NotFound();
        var item = await db.MaterialReturns.Include(x => x.QualityInspection).SingleOrDefaultAsync(x => x.Id == id);
        if (item == null) return NotFound();
        if (date.Value.Date < item.QualityInspection!.InspectedAt.Date)
            return TrackingResult(orderId.Value, "Ngày xử lý không thể trước ngày kiểm tra lô.", error: true);

        if (operation == "received" && !item.SupplierReceivedDate.HasValue)
        {
            item.SupplierReceivedDate = date.Value.Date;
            item.ReceivedNote = note;
        }
        else if (operation == "replacement" && !item.ReplacementDate.HasValue)
        {
            item.ReplacementDate = date.Value.Date;
            item.ReplacementNote = note;
        }
        else return TrackingResult(orderId.Value, "Mốc xử lý này đã được xác nhận.", error: true);

        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return TrackingResult(orderId.Value, "Đã cập nhật tiến độ đổi trả.");
    }

    [HttpGet]
    public async Task<IActionResult> SupplierDocuments(int id)
    {
        var supplier = await db.Suppliers.FindAsync(id);
        if (supplier == null) return NotFound();
        var documents = await db.SupplierDocuments.AsNoTracking().Where(x => x.SupplierId == id)
            .OrderBy(x => x.Archived).ThenBy(x => x.ExpiresOn).ThenByDescending(x => x.Id)
            .Select(x => new SupplierDocumentRow(x.Id, x.Category, x.Title, x.Number, x.ExpiresOn, x.Archived,
                x.AttachmentId, x.Attachment!.FileName)).ToListAsync();
        ViewBag.Categories = DocumentCategories;
        return View(new SupplierDocumentsView(supplier, documents));
    }

    [HttpPost]
    public async Task<IActionResult> AddSupplierDocument(int id, string? category, string? title, string? number,
        DateTime? expiresOn, IFormFile? attachment)
    {
        title = title?.Trim();
        number = number?.Trim() ?? "";
        if (!await db.Suppliers.AnyAsync(x => x.Id == id)) return NotFound();
        if (!ModelState.IsValid || !DocumentCategories.Contains(category) || string.IsNullOrEmpty(title)
            || title.Length > 150 || number.Length > 100)
            return DocumentsResult(id, "Hãy nhập đúng loại tài liệu và tên hồ sơ.", error: true);
        var file = await ReadAttachment(attachment);
        if (file == null) return DocumentsResult(id, "Tệp phải là PDF, JPG hoặc PNG hợp lệ, tối đa 5 MB.", error: true);

        db.SupplierDocuments.Add(new SupplierDocument { SupplierId = id, Category = category!, Title = title,
            Number = number, ExpiresOn = expiresOn?.Date, Attachment = file });
        await db.SaveChangesAsync();
        return DocumentsResult(id, "Đã lưu hồ sơ nhà cung cấp.");
    }

    [HttpPost]
    public async Task<IActionResult> ArchiveDocument(int id)
    {
        var document = await db.SupplierDocuments.FindAsync(id);
        if (document == null) return NotFound();
        await using var transaction = await db.Database.BeginTransactionAsync();
        document.Archived = true;
        await db.SaveChangesAsync();
        var expiring = $"supplier-doc-due-{id}";
        var expired = $"supplier-doc-expired-{id}";
        await db.SystemNotifications.Where(x => x.ReadAt == null && (x.NotificationKey == expiring || x.NotificationKey == expired))
            .ExecuteUpdateAsync(update => update.SetProperty(x => x.ReadAt, DateTime.Now));
        await transaction.CommitAsync();
        return DocumentsResult(document.SupplierId, "Đã lưu trữ hồ sơ và dừng nhắc hết hạn.");
    }

    [HttpGet]
    public async Task<IActionResult> Download(int id)
    {
        var attachment = await db.WorkflowAttachments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id);
        if (attachment == null) return NotFound();
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(attachment.Content, attachment.ContentType, attachment.FileName);
    }

    private static bool IsQuantity(decimal? quantity) => quantity is > 0 and <= MaxQuantity
        && Math.Round(quantity.Value, 2) == quantity.Value;

    private static async Task<WorkflowAttachment?> ReadAttachment(IFormFile? upload)
    {
        if (upload == null || upload.Length is <= 0 or > 5_000_000) return null;
        using var stream = new MemoryStream();
        await upload.CopyToAsync(stream);
        var bytes = stream.ToArray();
        var type = FileType(bytes);
        if (type == null) return null;
        var name = Path.GetFileName(upload.FileName);
        if (string.IsNullOrWhiteSpace(name) || name.Length > 255) return null;
        return new WorkflowAttachment { FileName = name, ContentType = type, Content = bytes };
    }

    private static string? FileType(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith("%PDF-"u8)) return "application/pdf";
        if (bytes.StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })) return "image/png";
        if (bytes.StartsWith(new byte[] { 255, 216, 255 })) return "image/jpeg";
        return null;
    }

    private IActionResult TrackingResult(int id, string message, bool error = false)
    {
        TempData[error ? "Error" : "Success"] = message;
        return RedirectToAction(nameof(OrderTracking), new { id });
    }

    private IActionResult DocumentsResult(int id, string message, bool error = false)
    {
        TempData[error ? "Error" : "Success"] = message;
        return RedirectToAction(nameof(SupplierDocuments), new { id });
    }
}
