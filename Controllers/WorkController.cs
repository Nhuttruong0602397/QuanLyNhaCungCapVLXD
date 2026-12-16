using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QuanLyNhaCungCapVLXD.Data;
using QuanLyNhaCungCapVLXD.Models;

namespace QuanLyNhaCungCapVLXD.Controllers;

[Authorize(Roles = "Nhân viên"), AutoValidateAntiforgeryToken]
public class WorkController(AppDbContext db) : Controller
{
    private int EmployeeId => int.Parse(User.FindFirstValue("UserId")!);

    public async Task<IActionResult> Index()
    {
        var today = DateTime.Today;
        var end = today.AddDays(4);
        var employeeId = EmployeeId;
        var requests = await db.PendingConsultationsForEmployee(employeeId).AsNoTracking()
            .OrderBy(item => item.CreatedAt).ThenBy(item => item.Id)
            .Select(item => new WorkItem(item.Id, item.MaterialName, item.Guest!.DisplayName, item.CreatedAt)).ToListAsync();
        var orders = await db.PurchaseOrders.AsNoTracking().Where(item => item.ExpectedDate >= today && item.ExpectedDate < end
                && (item.Status == "Đang giao" || item.Status == "Đang xử lý")
                && (item.ReceivedQuantity < item.Quantity || item.AdditionalLines.Any(line => line.ReceivedQuantity < line.Quantity)))
            .OrderBy(item => item.ExpectedDate).ThenBy(item => item.Id)
            .Select(item => new WorkItem(item.Id, item.Code, item.Supplier!.Name, item.ExpectedDate)).ToListAsync();
        var lots = await db.DeliveryLots.AsNoTracking().Where(item => item.DeliveryBatch!.PurchaseOrder!.Status != "Đã hủy"
                && item.Quantity > db.QualityInspections.Where(inspection => inspection.DeliveryLotId == item.Id)
                    .Sum(inspection => inspection.QuantityReceived)
                && (item.AssignedEmployeeId == null || item.AssignedEmployeeId == employeeId
                    || !db.ActiveEmployees.Any(employee => employee.Id == item.AssignedEmployeeId)))
            .OrderBy(item => item.DeliveryBatch!.ReceivedDate).ThenBy(item => item.Id)
            .Select(item => new WorkItem(item.Id, item.LotCode, item.Material!.Name, item.DeliveryBatch!.ReceivedDate)).ToListAsync();
        return View(new WorkQueue(requests, orders, lots));
    }

    [HttpGet]
    public async Task<IActionResult> Consultation(int id)
    {
        var item = await db.MaterialConsultations.AsNoTracking().Include(request => request.Guest)
            .Include(request => request.AssignedEmployee).Include(request => request.RespondedBy)
            .SingleOrDefaultAsync(request => request.Id == id);
        if (item == null) return NotFound();
        if (!await db.CanHandleAsync(item.AssignedEmployeeId, EmployeeId)) return Forbid();
        await FillHandoverAsync(item.Id, null);
        return View(item);
    }

    [HttpPost]
    public async Task<IActionResult> Reply(int id, string? reply)
    {
        reply = reply?.Trim();
        if (!ModelState.IsValid || string.IsNullOrEmpty(reply) || reply.Length > 2000)
            return Back(nameof(Consultation), id, "Nhập câu trả lời dài tối đa 2.000 ký tự.", true);

        await using var transaction = await db.Database.BeginTransactionAsync();
        var item = await LockConsultation(id);
        if (item == null) return NotFound();
        if (!await db.CanHandleAsync(item.AssignedEmployeeId, EmployeeId)) return Forbid();
        if (item.RespondedAt.HasValue) return Back(nameof(Consultation), id, "Yêu cầu đã được phản hồi.", true);

        item.AssignedEmployeeId = EmployeeId;
        item.RespondedById = EmployeeId;
        item.Reply = reply;
        item.RespondedAt = DateTime.Now;
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return Back(nameof(Consultation), id, "Đã gửi phản hồi cho khách.");
    }

    [HttpGet]
    public async Task<IActionResult> Lot(int id)
    {
        var lot = await db.DeliveryLots.AsNoTracking().Include(item => item.Material).Include(item => item.AssignedEmployee)
            .Include(item => item.DeliveryBatch).ThenInclude(batch => batch!.PurchaseOrder).SingleOrDefaultAsync(item => item.Id == id);
        if (lot == null) return NotFound();
        if (!await db.CanHandleAsync(lot.AssignedEmployeeId, EmployeeId)) return Forbid();
        await FillHandoverAsync(null, id);
        ViewBag.Pending = lot.DeliveryBatch!.PurchaseOrder!.Status != "Đã hủy" && await LotPendingAsync(lot);
        return View(lot);
    }

    [HttpPost]
    public async Task<IActionResult> Transfer(int id, string kind, int recipientId, string? reason)
    {
        if (kind is not ("consultation" or "lot")) return BadRequest();
        var action = kind == "consultation" ? nameof(Consultation) : nameof(Lot);
        reason = reason?.Trim();
        if (!ModelState.IsValid || string.IsNullOrEmpty(reason) || reason.Length > 500
            || recipientId == EmployeeId || !await db.ActiveEmployees.AnyAsync(employee => employee.Id == recipientId))
            return Back(action, id, "Chọn nhân viên đang hoạt động và nhập lý do bàn giao tối đa 500 ký tự.", true);

        await using var transaction = await db.Database.BeginTransactionAsync();
        var history = new WorkHandover { FromEmployeeId = EmployeeId, ToEmployeeId = recipientId, Reason = reason };
        MaterialConsultation? transferredConsultation = null;
        if (kind == "consultation")
        {
            var request = await LockConsultation(id);
            if (request == null) return NotFound();
            if (!await db.CanHandleAsync(request.AssignedEmployeeId, EmployeeId)) return Forbid();
            if (request.RespondedAt != null) return Back(action, id, "Yêu cầu đã được phản hồi.", true);
            request.AssignedEmployeeId = recipientId;
            history.MaterialConsultationId = id;
            transferredConsultation = request;
        }
        else
        {
            var orderId = await db.DeliveryLots.Where(item => item.Id == id)
                .Select(item => (int?)item.DeliveryBatch!.PurchaseOrderId).SingleOrDefaultAsync();
            if (!orderId.HasValue) return NotFound();
            var order = await db.LockOrderAsync(orderId.Value);
            if (order == null) return NotFound();
            var lot = await db.DeliveryLots.FindAsync(id);
            if (lot == null) return NotFound();
            if (!await db.CanHandleAsync(lot.AssignedEmployeeId, EmployeeId)) return Forbid();
            if (order.Status == "Đã hủy" || !await LotPendingAsync(lot))
                return Back(action, id, "Lô này không còn chờ kiểm tra.", true);
            lot.AssignedEmployeeId = recipientId;
            history.DeliveryLotId = id;
        }

        db.WorkHandovers.Add(history);
        await db.SaveChangesAsync();
        if (transferredConsultation != null) await ConsultationNotifications.PublishAsync(db, transferredConsultation, history);
        await transaction.CommitAsync();
        TempData["Success"] = "Đã bàn giao công việc.";
        return RedirectToAction(nameof(Index));
    }

    private Task<MaterialConsultation?> LockConsultation(int id) => db.MaterialConsultations
        .FromSqlInterpolated($"SELECT * FROM dbo.MaterialConsultations WITH (UPDLOCK, HOLDLOCK) WHERE Id = {id}").SingleOrDefaultAsync();

    private async Task<bool> LotPendingAsync(DeliveryLot lot) => lot.Quantity > await db.QualityInspections
        .Where(inspection => inspection.DeliveryLotId == lot.Id).SumAsync(inspection => inspection.QuantityReceived);

    private async Task FillHandoverAsync(int? consultationId, int? lotId)
    {
        ViewBag.Employees = await db.ActiveEmployees.Where(employee => employee.Id != EmployeeId)
            .OrderBy(employee => employee.DisplayName).ToListAsync();
        ViewBag.HandoverHistory = await db.WorkHandovers.AsNoTracking().Where(item =>
                consultationId.HasValue ? item.MaterialConsultationId == consultationId : item.DeliveryLotId == lotId)
            .Include(item => item.FromEmployee).Include(item => item.ToEmployee)
            .OrderByDescending(item => item.TransferredAt).ThenByDescending(item => item.Id).ToListAsync();
    }

    private IActionResult Back(string action, int id, string message, bool error = false)
    {
        TempData[error ? "Error" : "Success"] = message;
        return RedirectToAction(action, new { id });
    }
}

public record WorkItem(int Id, string Title, string Description, DateTime Date);
public record WorkQueue(List<WorkItem> Consultations, List<WorkItem> Orders, List<WorkItem> Lots);
