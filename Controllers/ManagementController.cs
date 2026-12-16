using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using QuanLyNhaCungCapVLXD.Data;
using QuanLyNhaCungCapVLXD.Models;
namespace QuanLyNhaCungCapVLXD.Controllers;
 [Authorize(Roles="Admin,Nhân viên")]
public class ManagementController(AppDbContext db):Controller {
 public async Task<IActionResult> Suppliers(string? q,string? group,string? status){var x=db.Suppliers.AsQueryable();if(!string.IsNullOrWhiteSpace(q))x=x.Where(s=>s.Name.Contains(q)||s.Code.Contains(q));if(!string.IsNullOrWhiteSpace(group))x=x.Where(s=>db.PurchaseOrders.Any(o=>o.SupplierId==s.Id&&o.Material!.Group==group));if(status=="active")x=x.Where(s=>s.Active);else if(status=="inactive")x=x.Where(s=>!s.Active);ViewBag.Q=q;ViewBag.Group=group;ViewBag.Status=status;ViewBag.Groups=await db.Materials.Select(m=>m.Group).Distinct().OrderBy(g=>g).ToListAsync();return View(await x.OrderBy(s=>s.Name).ToListAsync());}
 public async Task<IActionResult> SupplierDetails(int id){var supplier=await db.Suppliers.FindAsync(id);if(supplier==null)return NotFound();var orders=await db.PurchaseOrders.Include(o=>o.Material).Include(o=>o.AdditionalLines).ThenInclude(l=>l.Material).Where(o=>o.SupplierId==id).OrderByDescending(o=>o.OrderDate).ToListAsync();ViewBag.Orders=orders;ViewBag.Materials=orders.SelectMany(o=>new[]{o.Material}.Concat(o.AdditionalLines.Select(l=>l.Material))).Where(m=>m!=null).DistinctBy(m=>m!.Id).ToList();ViewBag.Score=(await SupplierScores.Get(db)).FirstOrDefault(x=>x.Supplier.Id==id);var months=Enumerable.Range(0,6).Select(i=>DateTime.Today.AddMonths(i-5)).ToList();var delivered=orders.Where(o=>o.DeliveredDate.HasValue).ToList();ViewBag.MonthLabels=months.Select(d=>d.ToString("MM/yyyy")).ToArray();ViewBag.MonthOnTime=months.Select(d=>{var rows=delivered.Where(o=>o.DeliveredDate!.Value.Year==d.Year&&o.DeliveredDate.Value.Month==d.Month).ToList();return rows.Count==0?(double?)null:Math.Round(100d*rows.Count(o=>o.DeliveredDate!.Value.Date<=o.ExpectedDate.Date)/rows.Count,1);}).ToArray();return View("SupplierDetails",supplier);}
 public IActionResult SupplierCreate()=>View("SupplierForm",new Supplier()); public async Task<IActionResult> SupplierEdit(int id)=>View("SupplierForm",await db.Suppliers.FindAsync(id)??new Supplier());
 [HttpPost,ValidateAntiForgeryToken] public async Task<IActionResult> SupplierSave(Supplier model){if(!ModelState.IsValid)return View("SupplierForm",model);if(model.Id==0)db.Suppliers.Add(model);else db.Suppliers.Update(model);await db.SaveChangesAsync();return RedirectToAction(nameof(Suppliers));}
 [Authorize(Roles="Admin"),HttpPost,ValidateAntiForgeryToken] public async Task<IActionResult> SupplierDelete(int id){var s=await db.Suppliers.FindAsync(id);if(s!=null){if(await db.PurchaseOrders.AnyAsync(x=>x.SupplierId==id) || await db.SupplierDocuments.AnyAsync(x=>x.SupplierId==id))s.Active=false;else db.Suppliers.Remove(s);await db.SaveChangesAsync();}return RedirectToAction(nameof(Suppliers));}
 public async Task<IActionResult> Materials(string? q,string? group){var x=db.Materials.AsQueryable();if(!string.IsNullOrWhiteSpace(q))x=x.Where(m=>m.Name.Contains(q)||m.Group.Contains(q));if(!string.IsNullOrWhiteSpace(group))x=x.Where(m=>m.Group==group);ViewBag.Q=q;ViewBag.Group=group;ViewBag.Groups=await db.MaterialGroups.Where(g=>g.Active).OrderBy(g=>g.Name).Select(g=>g.Name).ToListAsync();ViewBag.OrderCounts=await db.PurchaseOrders.GroupBy(o=>o.MaterialId).Select(g=>new{Id=g.Key,Count=g.Count()}).ToDictionaryAsync(x=>x.Id,x=>x.Count);return View(await x.OrderBy(m=>m.Group).ThenBy(m=>m.Name).ToListAsync());}
 [Authorize(Roles="Admin")] public async Task<IActionResult> MaterialCreate(){await FillGroups();return View("MaterialForm",new Material());} [Authorize(Roles="Admin")] public async Task<IActionResult> MaterialEdit(int id){await FillGroups();var model=await db.Materials.FindAsync(id);return model==null?NotFound():View("MaterialForm",model);}
 [Authorize(Roles="Admin"),HttpPost,ValidateAntiForgeryToken]public async Task<IActionResult> MaterialSave(Material model){if(!await db.MaterialGroups.AnyAsync(g=>g.Name==model.Group&&g.Active))ModelState.AddModelError(nameof(model.Group),"Chọn một nhóm vật liệu đang hoạt động.");if(!ModelState.IsValid){await FillGroups();return View("MaterialForm",model);}if(model.Id==0)db.Materials.Add(model);else db.Materials.Update(model);await db.SaveChangesAsync();return RedirectToAction(nameof(Materials));}
 [Authorize(Roles="Admin"),HttpPost,ValidateAntiForgeryToken]public async Task<IActionResult> MaterialDelete(int id){var m=await db.Materials.FindAsync(id);if(m!=null){if(await db.PurchaseOrders.AnyAsync(x=>x.MaterialId==id)){TempData["Error"]="Vật liệu đã có lịch sử mua hàng.";}else{db.Materials.Remove(m);await db.SaveChangesAsync();}}return RedirectToAction(nameof(Materials));}
 public async Task<IActionResult> Orders(string? q){var x=db.PurchaseOrders.Include(o=>o.Supplier).Include(o=>o.Material).Include(o=>o.AdditionalLines).ThenInclude(l=>l.Material).AsQueryable();if(!string.IsNullOrWhiteSpace(q))x=x.Where(o=>o.Code.Contains(q)||o.Supplier!.Name.Contains(q)||o.Material!.Name.Contains(q)||o.AdditionalLines.Any(l=>l.Material!.Name.Contains(q)));ViewBag.Q=q;return View(await x.OrderByDescending(o=>o.OrderDate).ToListAsync());}
 public async Task<IActionResult> OrderCreate(){await FillOptions();ViewBag.AdditionalLines=new List<PurchaseOrderLine>();return View("OrderForm",new PurchaseOrder{Code="DMH"+DateTime.Now.ToString("yyMMddHHmm"),OrderDate=DateTime.Today,ExpectedDate=DateTime.Today.AddDays(7)});}
 public async Task<IActionResult> OrderFromRequest(int requestId){var request=await db.PurchaseRequests.FirstOrDefaultAsync(x=>x.Id==requestId&&x.Status=="Đã phê duyệt"&&x.PurchaseOrderId==null);if(request==null)return NotFound();await FillOptions();ViewBag.AdditionalLines=new List<PurchaseOrderLine>();ViewBag.RequestId=request.Id;var materialId=request.MaterialId??await db.Materials.Where(x=>x.Name==request.MaterialName).Select(x=>(int?)x.Id).FirstOrDefaultAsync()??0;return View("OrderForm",new PurchaseOrder{Code="DMH"+DateTime.Now.ToString("yyMMddHHmm"),SupplierId=request.SuggestedSupplierId??0,MaterialId=materialId,Quantity=request.Quantity,UnitPrice=request.EstimatedUnitPrice??0,OrderDate=DateTime.Today,ExpectedDate=DateTime.Today.AddDays(7),Note="Tạo từ yêu cầu "+request.Code});}
 public async Task<IActionResult> OrderEdit(int id){await FillOptions();var order=await db.PurchaseOrders.Include(o=>o.AdditionalLines).FirstOrDefaultAsync(o=>o.Id==id);if(order==null)return NotFound();if(await HasRecordedOrderActivity(order))return RedirectToAction("OrderTracking","Operations",new{id});
 ViewBag.AdditionalLines=order.AdditionalLines.ToList();return View("OrderForm",order);}
 [HttpPost,ValidateAntiForgeryToken] public async Task<IActionResult> OrderSave(PurchaseOrder model,int[]? additionalMaterialIds,decimal?[]? additionalQuantities,decimal?[]? additionalUnitPrices,int? requestId){additionalMaterialIds??=Array.Empty<int>();additionalQuantities??=Array.Empty<decimal?>();additionalUnitPrices??=Array.Empty<decimal?>();var lines=new List<PurchaseOrderLine>();if(additionalMaterialIds.Length!=additionalQuantities.Length||additionalMaterialIds.Length!=additionalUnitPrices.Length)ModelState.AddModelError("","Danh sách vật liệu bổ sung không hợp lệ.");for(var i=0;i<Math.Min(additionalMaterialIds.Length,Math.Min(additionalQuantities.Length,additionalUnitPrices.Length));i++){var materialId=additionalMaterialIds[i];var quantity=additionalQuantities[i];var price=additionalUnitPrices[i];if(materialId==0&&!quantity.HasValue&&!price.HasValue)continue;if(materialId<=0||!quantity.HasValue||quantity.Value<=0||!price.HasValue||price.Value<=0){ModelState.AddModelError("","Mỗi dòng bổ sung cần có vật liệu, số lượng và đơn giá lớn hơn 0.");continue;}if(!await db.Materials.AnyAsync(m=>m.Id==materialId)){ModelState.AddModelError("","Có vật liệu bổ sung không còn tồn tại.");continue;}lines.Add(new PurchaseOrderLine{MaterialId=materialId,Quantity=quantity.Value,UnitPrice=price.Value});}if(model.Quantity<=0)ModelState.AddModelError(nameof(model.Quantity),"Số lượng đặt phải lớn hơn 0.");if(model.UnitPrice<=0)ModelState.AddModelError(nameof(model.UnitPrice),"Đơn giá phải lớn hơn 0.");if(model.ReceivedQuantity<0||model.ReceivedQuantity>model.Quantity)ModelState.AddModelError(nameof(model.ReceivedQuantity),"Số lượng nhận phải từ 0 đến số lượng đặt.");if(model.ExpectedDate<model.OrderDate)ModelState.AddModelError(nameof(model.ExpectedDate),"Ngày giao dự kiến không thể trước ngày đặt.");if(model.DeliveredDate.HasValue&&model.DeliveredDate.Value.Date<model.OrderDate.Date)ModelState.AddModelError(nameof(model.DeliveredDate),"Ngày giao không thể trước ngày đặt.");if(!new[]{"Đang xử lý","Đang giao","Đã giao","Giao trễ","Đã hủy"}.Contains(model.Status))ModelState.AddModelError(nameof(model.Status),"Trạng thái đơn hàng không hợp lệ.");if(model.Status!="Đã hủy"&&model.DeliveredDate.HasValue)model.Status=model.DeliveredDate.Value.Date>model.ExpectedDate.Date?"Giao trễ":"Đã giao";if(!await db.Suppliers.AnyAsync(x=>x.Id==model.SupplierId&&x.Active))ModelState.AddModelError(nameof(model.SupplierId),"Nhà cung cấp không hợp lệ hoặc đã ngừng hoạt động.");if(!await db.Materials.AnyAsync(x=>x.Id==model.MaterialId))ModelState.AddModelError(nameof(model.MaterialId),"Vật liệu không tồn tại.");if(await db.PurchaseOrders.AnyAsync(x=>x.Code==model.Code&&x.Id!=model.Id))ModelState.AddModelError(nameof(model.Code),"Mã đơn hàng đã tồn tại.");if(!ModelState.IsValid){await FillOptions();ViewBag.AdditionalLines=lines;ViewBag.RequestId=requestId;return View("OrderForm",model);}
        await using var transaction = await db.Database.BeginTransactionAsync();
        PurchaseOrder target;
        if (model.Id == 0)
        {
            target = model;
            db.PurchaseOrders.Add(target);
        }
        else
        {
            var current = await db.LockOrderAsync(model.Id);
            if (current == null) return NotFound();
            if (await HasRecordedOrderActivity(current))
            {
                TempData["Error"] = "Đơn đã có giao nhận, hóa đơn hoặc nghiệm thu. Hãy dùng trang theo dõi đơn.";
                return RedirectToAction("OrderTracking", "Operations", new { id = current.Id });
            }
            if (model.ExpectedDate.Date != current.ExpectedDate.Date)
            {
                TempData["Error"] = "Hãy dùng mục Lịch giao để đổi ngày và lưu lý do.";
                return RedirectToAction("OrderTracking", "Operations", new { id = current.Id });
            }
            target = current;
            model.ReceivedQuantity = target.ReceivedQuantity;
            model.DeliveredDate = target.DeliveredDate;
            model.Quality = target.Quality;
            db.Entry(target).CurrentValues.SetValues(model);
            db.PurchaseOrderLines.RemoveRange(target.AdditionalLines);
            target.AdditionalLines.Clear();
        }
        foreach (var line in lines) target.AdditionalLines.Add(line);
        await db.SaveChangesAsync();
        if (requestId.HasValue)
        {
            var request = await db.PurchaseRequests.FirstOrDefaultAsync(x => x.Id == requestId
                && x.Status == "Đã phê duyệt" && x.PurchaseOrderId == null);
            if (request != null)
            {
                request.PurchaseOrderId = target.Id;
                await db.SaveChangesAsync();
            }
        }
        await transaction.CommitAsync();
        TempData["Success"] = "Đã lưu đơn mua hàng.";
        return RedirectToAction(nameof(Orders));
    }

    private async Task<bool> HasRecordedOrderActivity(PurchaseOrder order) => order.DeliveredDate.HasValue
        || order.ReceivedQuantity > 0 || order.AdditionalLines.Any(x => x.ReceivedQuantity > 0)
        || await db.HasDetailedOrderRecordsAsync(order.Id);

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> OrderDelete(int id, string? q) => CancelOrders([id], q);

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CancelOrders(int[]? ids, string? q)
    {
        var selectedIds = ids?.Distinct().ToArray() ?? [];
        if (selectedIds.Length == 0)
        {
            TempData["Error"] = "Hãy chọn ít nhất một đơn cần hủy.";
            return RedirectToAction(nameof(Orders), new { q });
        }

        var cancelled = await db.PurchaseOrders
            .Where(order => selectedIds.Contains(order.Id) && order.Status != "Đã hủy"
                && !order.DeliveredDate.HasValue && order.ReceivedQuantity == 0
                && !order.AdditionalLines.Any(line => line.ReceivedQuantity > 0))
            .ExecuteUpdateAsync(update => update.SetProperty(order => order.Status, "Đã hủy"));

        if (cancelled > 0)
            TempData["Success"] = $"Đã hủy {cancelled} đơn mua hàng.";
        if (cancelled < selectedIds.Length)
            TempData["Error"] = $"{selectedIds.Length - cancelled} đơn không thể hủy vì đã giao nhận, đã hủy hoặc không còn tồn tại.";

        return RedirectToAction(nameof(Orders), new { q });
    }

 public async Task<IActionResult> Deliveries(){ViewBag.BatchOrderIds=(await db.DeliveryBatches.Select(x=>x.PurchaseOrderId).Distinct().ToListAsync()).ToHashSet();return View(await db.PurchaseOrders.Where(o=>o.Status!="Đã hủy").Include(o=>o.Supplier).Include(o=>o.Material).Include(o=>o.AdditionalLines).ThenInclude(l=>l.Material).OrderByDescending(o=>o.ExpectedDate).ToListAsync());}
 [HttpPost,ValidateAntiForgeryToken]public async Task<IActionResult> DeliverySave(int id,decimal receivedQuantity,DateTime? deliveredDate,string quality,string status,Dictionary<int,decimal>? additionalReceived){await using var transaction=await db.Database.BeginTransactionAsync();var o=await db.LockOrderAsync(id);if(o!=null){
 if(o.Status=="Đã hủy"||await db.DeliveryBatches.AnyAsync(x=>x.PurchaseOrderId==id)){TempData["Error"]="Hãy quản lý giao nhận theo đợt trong trang theo dõi đơn.";return RedirectToAction("OrderTracking","Operations",new{id});}
 if(receivedQuantity<0||receivedQuantity>o.Quantity){TempData["Error"]="Số lượng nhận phải từ 0 đến số lượng đặt.";return RedirectToAction(nameof(Deliveries));}foreach(var line in o.AdditionalLines){if(additionalReceived==null||!additionalReceived.TryGetValue(line.Id,out var amount)||amount<0||amount>line.Quantity){TempData["Error"]="Số lượng nhận của từng dòng vật liệu phải hợp lệ.";return RedirectToAction(nameof(Deliveries));}line.ReceivedQuantity=amount;}if(additionalReceived!=null&&additionalReceived.Keys.Any(k=>!o.AdditionalLines.Any(l=>l.Id==k))){TempData["Error"]="Có dòng vật liệu giao nhận không hợp lệ.";return RedirectToAction(nameof(Deliveries));}if(deliveredDate.HasValue&&deliveredDate.Value.Date<o.OrderDate.Date){TempData["Error"]="Ngày giao không thể trước ngày đặt hàng.";return RedirectToAction(nameof(Deliveries));}if(!new[]{"Đạt yêu cầu","Không đạt","Chưa đánh giá"}.Contains(quality)||!new[]{"Đã giao","Giao trễ","Đang giao","Đang xử lý"}.Contains(status)){TempData["Error"]="Thông tin nghiệm thu không hợp lệ.";return RedirectToAction(nameof(Deliveries));}if(quality!="Chưa đánh giá"&&!deliveredDate.HasValue){TempData["Error"]="Chỉ ghi nhận chất lượng sau khi có ngày giao thực tế.";return RedirectToAction(nameof(Deliveries));}o.ReceivedQuantity=receivedQuantity;o.DeliveredDate=deliveredDate;o.Quality=quality;o.Status=deliveredDate.HasValue?(deliveredDate.Value.Date>o.ExpectedDate.Date?"Giao trễ":"Đã giao"):"Đang giao";await db.SaveChangesAsync();await transaction.CommitAsync();}return RedirectToAction(nameof(Deliveries));}
 [Authorize(Roles="Admin")] public async Task<IActionResult> Evaluations(string? group,DateTime? from,DateTime? to){ViewBag.Group=group;ViewBag.From=from?.ToString("yyyy-MM-dd");ViewBag.To=to?.ToString("yyyy-MM-dd");ViewBag.Groups=await db.MaterialGroups.Where(g=>g.Active).OrderBy(g=>g.Name).Select(g=>g.Name).ToListAsync();return View(await SupplierScores.Get(db,group,from,to));}
 [Authorize(Roles="Admin")] public async Task<IActionResult> Reports(){ViewBag.Orders=await db.PurchaseOrders.CountAsync();ViewBag.Suppliers=await db.Suppliers.CountAsync(s=>s.Active);ViewBag.Spend=await db.PurchaseOrders.SumAsync(o=>(decimal?)(o.Quantity*o.UnitPrice+o.AdditionalLines.Sum(l=>l.Quantity*l.UnitPrice)))??0;ViewBag.Rankings=await SupplierScores.Get(db);var monthly=await db.PurchaseOrders.Where(o=>o.OrderDate>=DateTime.Today.AddMonths(-5).AddDays(-DateTime.Today.Day+1)).GroupBy(o=>new{ o.OrderDate.Year,o.OrderDate.Month}).Select(g=>new{g.Key.Year,g.Key.Month,Spend=g.Sum(o=>o.Quantity*o.UnitPrice+o.AdditionalLines.Sum(l=>l.Quantity*l.UnitPrice))}).ToListAsync();var months=Enumerable.Range(0,6).Select(i=>DateTime.Today.AddMonths(i-5)).ToList();ViewBag.MonthLabels=months.Select(d=>d.ToString("MM/yyyy")).ToArray();ViewBag.MonthSpend=months.Select(d=>monthly.Where(x=>x.Year==d.Year&&x.Month==d.Month).Select(x=>(double?)x.Spend).FirstOrDefault()??0d).ToArray();return View();}
 [Authorize(Roles="Admin")] public async Task<IActionResult> Export(){var orders=await db.PurchaseOrders.Include(o=>o.Supplier).Include(o=>o.Material).Include(o=>o.AdditionalLines).ThenInclude(l=>l.Material).OrderByDescending(o=>o.OrderDate).ToListAsync();var rows=orders.SelectMany(o=>new[]{(Order:o,Material:o.Material?.Name,Quantity:o.Quantity,Received:o.ReceivedQuantity,UnitPrice:o.UnitPrice)}.Concat(o.AdditionalLines.Select(l=>(Order:o,Material:l.Material?.Name,Quantity:l.Quantity,Received:l.ReceivedQuantity,UnitPrice:l.UnitPrice))));var csv="Mã đơn,Nhà cung cấp,Vật liệu,Số lượng,Đã nhận,Đơn giá,Thành tiền,Ngày đặt,Ngày dự kiến,Ngày giao,Trạng thái,Chất lượng\r\n"+string.Join("\r\n",rows.Select(x=>string.Join(",",new[]{x.Order.Code,x.Order.Supplier?.Name,x.Material,x.Quantity.ToString(),x.Received.ToString(),x.UnitPrice.ToString(),(x.Quantity*x.UnitPrice).ToString(),x.Order.OrderDate.ToString("yyyy-MM-dd"),x.Order.ExpectedDate.ToString("yyyy-MM-dd"),x.Order.DeliveredDate?.ToString("yyyy-MM-dd"),x.Order.Status,x.Order.Quality}.Select(v=>"\""+(v??"").Replace("\"","\"\"")+"\""))));return File(System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(csv)).ToArray(),"text/csv; charset=utf-8","bao-cao-mua-hang.csv");} [Authorize(Roles="Admin")] public async Task<IActionResult> MaterialGroups(){ViewBag.Usage=await db.Materials.GroupBy(m=>m.Group).Select(g=>new {Name=g.Key,Count=g.Count()}).ToDictionaryAsync(x=>x.Name,x=>x.Count);return View(await db.MaterialGroups.OrderBy(g=>g.Name).ToListAsync());}
 [Authorize(Roles="Admin"),HttpPost,ValidateAntiForgeryToken] public async Task<IActionResult> GroupSave(int? id,string? name,string? description){name=name?.Trim()??"";description=description?.Trim()??"";if(string.IsNullOrWhiteSpace(name)){TempData["Error"]="Tên nhóm không được để trống.";return RedirectToAction(nameof(MaterialGroups));}var group=id.HasValue?await db.MaterialGroups.FindAsync(id.Value):null;if(id.HasValue&&group==null)return NotFound();if(await db.MaterialGroups.AnyAsync(g=>g.Name==name&&g.Id!=(id??0))){TempData["Error"]="Tên nhóm vật liệu đã tồn tại.";return RedirectToAction(nameof(MaterialGroups));}if(group==null){group=new MaterialGroup{Name=name,Description=description};db.MaterialGroups.Add(group);}else{var oldName=group.Name;group.Name=name;group.Description=description;var materials=await db.Materials.Where(m=>m.Group==oldName).ToListAsync();materials.ForEach(m=>m.Group=name);}await db.SaveChangesAsync();TempData["Success"]="Đã lưu nhóm vật liệu.";return RedirectToAction(nameof(MaterialGroups));}
 [Authorize(Roles="Admin"),HttpPost,ValidateAntiForgeryToken] public async Task<IActionResult> GroupDelete(int id){var group=await db.MaterialGroups.FindAsync(id);if(group==null)return NotFound();if(await db.Materials.AnyAsync(m=>m.Group==group.Name)){TempData["Error"]="Nhóm đang được vật liệu sử dụng; hãy chuyển hoặc xóa vật liệu trước.";}else{db.MaterialGroups.Remove(group);await db.SaveChangesAsync();TempData["Success"]="Đã xóa nhóm vật liệu.";}return RedirectToAction(nameof(MaterialGroups));}
 private async Task FillGroups(){ViewBag.MaterialGroups=await db.MaterialGroups.Where(g=>g.Active).OrderBy(g=>g.Name).ToListAsync();}
 private async Task FillOptions(){ViewBag.Suppliers=await db.Suppliers.Where(s=>s.Active).OrderBy(s=>s.Name).ToListAsync();ViewBag.Materials=await db.Materials.OrderBy(m=>m.Name).ToListAsync();}
}
