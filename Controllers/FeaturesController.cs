using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QuanLyNhaCungCapVLXD.Data;
using QuanLyNhaCungCapVLXD.Models;

namespace QuanLyNhaCungCapVLXD.Controllers;

[Authorize(Roles = "Admin,Nhân viên")]
public class FeaturesController(AppDbContext db, IWebHostEnvironment env) : Controller
{
    private int UserId => int.TryParse(User.FindFirstValue("UserId"), out var id) ? id : 0;

    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> PriceComparison(int? materialId, DateTime? from, DateTime? to, int? supplierId, string? group)
    {
        var materials = await db.Materials.OrderBy(x => x.Group).ThenBy(x => x.Name).ToListAsync();
        ViewBag.Materials = materials;
        if (!materialId.HasValue)
        {
            var materialIdsWithPrices = await db.PurchaseOrders
                .Where(x => x.Status != "Đã hủy" && x.UnitPrice > 0)
                .Select(x => x.MaterialId)
                .Union(db.PurchaseOrderLines
                    .Where(x => x.PurchaseOrder!.Status != "Đã hủy" && x.UnitPrice > 0)
                    .Select(x => x.MaterialId))
                .ToListAsync();
            materialId = materials.FirstOrDefault(x => x.Unit == "bao" && materialIdsWithPrices.Contains(x.Id))?.Id
                ?? materials.FirstOrDefault(x => materialIdsWithPrices.Contains(x.Id))?.Id;
        }
        ViewBag.Groups = await db.MaterialGroups.OrderBy(x => x.Name).Select(x => x.Name).ToListAsync();
        ViewBag.Group = group;
        var suppliers = materialId.HasValue ? await PricedSuppliers(materialId.Value) : new List<Supplier>();
        ViewBag.Suppliers = suppliers;
        if (!suppliers.Any(supplier => supplier.Id == supplierId)) supplierId = null;
        ViewBag.MaterialId = materialId; ViewBag.From = from?.ToString("yyyy-MM-dd"); ViewBag.To = to?.ToString("yyyy-MM-dd"); ViewBag.SupplierId = supplierId;
        if (!materialId.HasValue) return View(new List<PricePoint>());
        var material = await db.Materials.FindAsync(materialId.Value); if (material == null) return NotFound(); ViewBag.Material = material;
        var rows = await GetPriceHistory(material, from, to, supplierId);
        ViewBag.Low = rows.Count > 0 ? rows.Min(x => x.Price) : 0;
        ViewBag.High = rows.Count > 0 ? rows.Max(x => x.Price) : 0;
        ViewBag.Average = rows.Count > 0 ? rows.Average(x => x.Price) : 0;
        return View(rows);
    }

    [Authorize(Roles = "Admin")]
    [HttpGet]
    public async Task<IActionResult> MaterialComparison(int? materialId, int? supplier1Id, int? supplier2Id,
        int? supplier3Id, bool compare = false, bool loadMaterial = false)
    {
        var materials = await db.Materials.AsNoTracking().OrderBy(material => material.Name).ToListAsync();
        var material = materials.FirstOrDefault(item => item.Id == materialId);
        var suppliers = material == null ? new List<Supplier>() : await PricedSuppliers(material.Id);
        var selections = loadMaterial ? new int?[3] : new[] { supplier1Id, supplier2Id, supplier3Id };
        var supplierIds = selections.OfType<int>().ToArray();
        var rows = new List<MaterialSupplierComparisonRow>();
        if (!loadMaterial && (compare || supplierIds.Length > 0))
        {
            if (material == null)
                ModelState.AddModelError(nameof(materialId), "Hãy chọn một vật liệu.");
            if (!supplier1Id.HasValue || !supplier2Id.HasValue || supplierIds.Distinct().Count() != supplierIds.Length
                || supplierIds.Any(id => !suppliers.Any(supplier => supplier.Id == id)))
                ModelState.AddModelError("", "Hãy chọn hai hoặc ba nhà cung cấp khác nhau có đơn giá cho vật liệu này.");

            if (ModelState.IsValid && material != null)
                rows = await CompareMaterialSuppliers(material.Id, supplierIds, suppliers);
        }

        return View(new MaterialSupplierComparison(materials, suppliers, material, selections, rows));
    }

    private Task<List<Supplier>> PricedSuppliers(int materialId)
    {
        var orders = db.PurchaseOrders.Where(order => order.Status != "Đã hủy");
        var supplierIds = orders
            .Where(order => order.MaterialId == materialId && order.Quantity > 0 && order.UnitPrice > 0)
            .Select(order => order.SupplierId)
            .Union(from line in db.PurchaseOrderLines
                   join order in orders on line.PurchaseOrderId equals order.Id
                   where line.MaterialId == materialId && line.Quantity > 0 && line.UnitPrice > 0
                   select order.SupplierId);
        return db.Suppliers.AsNoTracking().Where(supplier => supplierIds.Contains(supplier.Id))
            .OrderBy(supplier => supplier.Name).ToListAsync();
    }

    private async Task<List<MaterialSupplierComparisonRow>> CompareMaterialSuppliers(int materialId,
        int[] supplierIds, List<Supplier> suppliers)
    {
        var orders = db.PurchaseOrders.Where(order => order.Status != "Đã hủy" && supplierIds.Contains(order.SupplierId));
        var inspections = await (
            from inspection in db.QualityInspections
            join order in orders on inspection.PurchaseOrderId equals order.Id
            where inspection.MaterialId == materialId && inspection.QuantityReceived > 0
                && inspection.AcceptedQuantity >= 0 && inspection.AcceptedQuantity <= inspection.QuantityReceived
            group inspection by order.SupplierId into matches
            select new
            {
                SupplierId = matches.Key,
                Accepted = matches.Sum(inspection => inspection.AcceptedQuantity),
                Inspected = matches.Sum(inspection => inspection.QuantityReceived),
                Count = matches.Count()
            }
        ).ToDictionaryAsync(result => result.SupplierId);

        var mainLines = orders.Where(order => order.MaterialId == materialId && order.Quantity > 0 && order.UnitPrice > 0)
            .Select(order => new { order.SupplierId, OrderId = order.Id, order.OrderDate, order.Code, order.Quantity, order.UnitPrice });
        var additionalLines = from line in db.PurchaseOrderLines
                              join order in orders on line.PurchaseOrderId equals order.Id
                              where line.MaterialId == materialId && line.Quantity > 0 && line.UnitPrice > 0
                              select new { order.SupplierId, OrderId = order.Id, order.OrderDate, order.Code, line.Quantity, line.UnitPrice };
        var totalsByOrder = mainLines.Concat(additionalLines)
            .GroupBy(line => new { line.SupplierId, line.OrderId, line.OrderDate, line.Code })
            .Select(group => new
            {
                group.Key.SupplierId, group.Key.OrderId, group.Key.OrderDate, group.Key.Code,
                Cost = group.Sum(line => line.Quantity * line.UnitPrice),
                Quantity = group.Sum(line => line.Quantity)
            });

        var rows = new List<MaterialSupplierComparisonRow>();
        foreach (var supplierId in supplierIds)
        {
            var latest = await totalsByOrder.Where(order => order.SupplierId == supplierId)
                .OrderByDescending(order => order.OrderDate).ThenByDescending(order => order.OrderId)
                .FirstOrDefaultAsync();
            var quality = inspections.GetValueOrDefault(supplierId);
            var supplier = suppliers.First(item => item.Id == supplierId);
            rows.Add(new MaterialSupplierComparisonRow(supplier.Name,
                latest == null ? null : Math.Round(latest.Cost / latest.Quantity, 2),
                latest?.Code, latest?.OrderDate, quality?.Accepted, quality?.Inspected, quality?.Count ?? 0));
        }
        return rows;
    }

    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> PriceExport(int materialId, DateTime? from, DateTime? to, int? supplierId)
    {
        var material = await db.Materials.FindAsync(materialId);
        if (material == null) return NotFound();
        var rows = await GetPriceHistory(material, from, to, supplierId);
        static string Csv(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
        var csv = "Ngày,Mã đơn,Nhà cung cấp,Vật liệu,Đơn vị,Đơn giá\r\n" + string.Join("\r\n",
            rows.Select(x => $"{x.Date:yyyy-MM-dd},{Csv(x.OrderCode)},{Csv(x.Supplier)},{Csv(material.Name)},{Csv(x.Unit)},{x.Price.ToString(System.Globalization.CultureInfo.InvariantCulture)}"));
        var encoding = System.Text.Encoding.UTF8;
        return File(encoding.GetPreamble().Concat(encoding.GetBytes(csv)).ToArray(),
            "text/csv; charset=utf-8", "so-sanh-gia.csv");
    }

    private async Task<List<PricePoint>> GetPriceHistory(Material material, DateTime? from, DateTime? to, int? supplierId)
    {
        var orders = db.PurchaseOrders.Where(x => x.Status != "Đã hủy");
        if (from.HasValue) orders = orders.Where(x => x.OrderDate >= from.Value.Date);
        if (to.HasValue && to.Value.Date < DateTime.MaxValue.Date)
        {
            var end = to.Value.Date.AddDays(1);
            orders = orders.Where(x => x.OrderDate < end);
        }
        if (supplierId.HasValue) orders = orders.Where(x => x.SupplierId == supplierId.Value);

        var primaryPrices = await orders.Where(x => x.MaterialId == material.Id && x.UnitPrice > 0)
            .Select(x => new PricePoint(x.OrderDate, x.Supplier!.Name, x.Code, x.UnitPrice, material.Unit))
            .ToListAsync();
        var additionalPrices = await (
            from line in db.PurchaseOrderLines
            join order in orders on line.PurchaseOrderId equals order.Id
            where line.MaterialId == material.Id && line.UnitPrice > 0
            select new PricePoint(order.OrderDate, order.Supplier!.Name, order.Code, line.UnitPrice, material.Unit))
            .ToListAsync();
        return primaryPrices.Concat(additionalPrices).OrderBy(x => x.Date).ToList();
    }

    public async Task<IActionResult> Inspections(string? q, int page = 1)
    {
        var query = db.QualityInspections.Include(x => x.PurchaseOrder).ThenInclude(x => x!.Supplier).Include(x => x.Material).Include(x => x.Inspector).AsQueryable(); if (!string.IsNullOrWhiteSpace(q)) query = query.Where(x => x.PurchaseOrder!.Code.Contains(q) || x.PurchaseOrder.Supplier!.Name.Contains(q) || x.Material!.Name.Contains(q));
        const int size = 20; ViewBag.Q = q; var total = await query.CountAsync(); return View(new PagedResult<QualityInspection>{ Items = await query.OrderByDescending(x => x.InspectedAt).Skip((Math.Max(1,page)-1)*size).Take(size).ToListAsync(), Page = Math.Max(1,page), PageSize = size, TotalItems = total });
    }
    public async Task<IActionResult> InspectionCreate(int? orderId, string? sample) { await FillInspection(); if(!orderId.HasValue && !string.IsNullOrEmpty(sample)){var candidate=((List<PurchaseOrder>)ViewBag.Orders).FirstOrDefault();if(candidate!=null)orderId=candidate.Id;}var model=new QualityInspection{PurchaseOrderId=orderId??0};if(orderId.HasValue){var order=((List<PurchaseOrder>)ViewBag.Orders).FirstOrDefault(x=>x.Id==orderId);if(order!=null){model.MaterialId=order.MaterialId;model.QuantityReceived=order.ReceivedQuantity;if(sample=="pass")model.AcceptedQuantity=order.ReceivedQuantity;else if(sample=="partial"){model.RejectedQuantity=Math.Min(order.ReceivedQuantity,Math.Max(1,Math.Round(order.ReceivedQuantity*.05m,2)));model.AcceptedQuantity=order.ReceivedQuantity-model.RejectedQuantity;model.DefectDescription="Mẫu tham khảo: ghi rõ bao rách, vật liệu ẩm hoặc sai quy cách sau khi kiểm tra thực tế.";}else if(sample=="fail"){model.RejectedQuantity=order.ReceivedQuantity;model.DefectDescription="Mẫu tham khảo: ghi rõ lỗi và chỉ xác nhận không đạt nếu kiểm tra thực tế đúng như mô tả.";}}}ViewBag.Sample=sample;return View("InspectionForm",model); }
    [HttpPost, ValidateAntiForgeryToken] public async Task<IActionResult> InspectionSave(QualityInspection model, IFormFile? evidence)
    {
        if(model.Id==0)model.Code="KTCL"+DateTime.Now.ToString("yyMMddHHmmssfff");
        if (model.AcceptedQuantity + model.RejectedQuantity != model.QuantityReceived) ModelState.AddModelError(nameof(model.AcceptedQuantity), "Số lượng đạt + không đạt phải bằng số lượng nhận.");
        var previous = model.Id == 0 ? null : await db.QualityInspections.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == model.Id);
        if (model.Id != 0 && previous == null) return NotFound();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var order = await db.LockOrderAsync(previous?.PurchaseOrderId ?? model.PurchaseOrderId);
        if (order == null || order.Id != model.PurchaseOrderId || order.Status == "Đã hủy")
            ModelState.AddModelError(nameof(model.PurchaseOrderId), "Đơn hàng không hợp lệ hoặc đã hủy.");
        if (order != null && (model.DeliveryLotId.HasValue || previous?.DeliveryLotId != null
            || await db.DeliveryBatches.AnyAsync(x => x.PurchaseOrderId == order.Id)
            || (previous != null && await db.MaterialReturns.AnyAsync(x => x.QualityInspectionId == previous.Id))))
        {
            TempData["Error"] = "Đơn đã có theo dõi lô hoặc đổi trả. Hãy xem các phiếu trên trang theo dõi đơn.";
            return RedirectToAction("OrderTracking", "Operations", new { id = order.Id });
        }
        if (model.InspectorId == 0) model.InspectorId = UserId;
        string? evidenceExt=null;if (evidence is { Length: > 0 }) { evidenceExt=Path.GetExtension(evidence.FileName).ToLowerInvariant(); if (evidence.Length > 5*1024*1024 || !new[]{".jpg",".jpeg",".png",".webp"}.Contains(evidenceExt)) ModelState.AddModelError("evidence", "Ảnh phải là JPG, PNG hoặc WEBP, tối đa 5 MB."); }
        model.Outcome = model.RejectedQuantity == 0 ? "Đạt" : model.AcceptedQuantity == 0 ? "Không đạt" : "Đạt một phần"; model.InspectedAt=DateTime.Now;
        if(order!=null){var line=model.PurchaseOrderLineId.HasValue?order.AdditionalLines.FirstOrDefault(x=>x.Id==model.PurchaseOrderLineId.Value):null;var expected=line?.ReceivedQuantity??order.ReceivedQuantity;var expectedMaterial=line?.MaterialId??order.MaterialId;if(model.PurchaseOrderLineId.HasValue&&line==null)ModelState.AddModelError(nameof(model.PurchaseOrderLineId),"Dòng vật liệu không thuộc đơn hàng.");if(model.MaterialId!=expectedMaterial)ModelState.AddModelError(nameof(model.MaterialId),"Vật liệu không khớp với đơn hàng đã chọn.");if(model.QuantityReceived>expected)ModelState.AddModelError(nameof(model.QuantityReceived),"Số lượng kiểm tra không vượt quá lượng đã nhận thực tế.");}
        if (!ModelState.IsValid) { await FillInspection(); ViewBag.Sample="partial";return View("InspectionForm",model); }
        if(evidence is {Length:>0}){var dir=Path.Combine(env.WebRootPath,"uploads","quality");Directory.CreateDirectory(dir);var name=Guid.NewGuid()+evidenceExt;await using var fs=System.IO.File.Create(Path.Combine(dir,name));await evidence.CopyToAsync(fs);model.ImagePath="/uploads/quality/"+name;}
        model.MaterialId = model.MaterialId == 0 ? order!.MaterialId : model.MaterialId;model.InspectorId=UserId;QualityInspection target;if(model.Id==0){target=model;db.QualityInspections.Add(target);}else{target=await db.QualityInspections.FindAsync(model.Id)??throw new InvalidOperationException();var oldPath=target.ImagePath;db.Entry(target).CurrentValues.SetValues(model);target.InspectorId=UserId;if(model.ImagePath==null)target.ImagePath=oldPath;} if (order != null && model.PurchaseOrderLineId == null) order.Quality = model.Outcome;
        await db.SaveChangesAsync(); await transaction.CommitAsync(); TempData["Success"]="Đã lưu phiếu kiểm tra chất lượng."; return RedirectToAction(nameof(Inspections));
    }
    public async Task<IActionResult> InspectionDetails(int id)
    {
        var inspection = await db.QualityInspections.Include(x => x.PurchaseOrder).ThenInclude(x => x!.Supplier)
            .Include(x => x.Material).Include(x => x.Inspector).Include(x => x.DeliveryLot).FirstOrDefaultAsync(x => x.Id == id);
        if (inspection == null) return NotFound();
        var returned = await db.MaterialReturns.Where(x => x.QualityInspectionId == id).SumAsync(x => x.Quantity);
        ViewBag.Returnable = Math.Max(0, inspection.RejectedQuantity - returned);
        ViewBag.CanEdit = inspection.DeliveryLotId == null && returned == 0
            && !await db.DeliveryBatches.AnyAsync(x => x.PurchaseOrderId == inspection.PurchaseOrderId);
        return View(inspection);
    }

    public async Task<IActionResult> InspectionEdit(int id)
    {
        var inspection = await db.QualityInspections.FindAsync(id);
        if (inspection == null) return NotFound();
        if (inspection.DeliveryLotId != null || await db.MaterialReturns.AnyAsync(x => x.QualityInspectionId == id)
            || await db.DeliveryBatches.AnyAsync(x => x.PurchaseOrderId == inspection.PurchaseOrderId))
            return RedirectToAction(nameof(InspectionDetails), new { id });
        await FillInspection();
        return View("InspectionForm", inspection);
    }

    [Authorize(Roles = "Admin"), HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> InspectionDelete(int id)
    {
        var orderId = await db.QualityInspections.Where(x => x.Id == id).Select(x => (int?)x.PurchaseOrderId).SingleOrDefaultAsync();
        if (!orderId.HasValue) return NotFound();
        await using var transaction = await db.Database.BeginTransactionAsync();
        if (await db.LockOrderAsync(orderId.Value) == null) return NotFound();
        var inspection = await db.QualityInspections.FindAsync(id);
        if (inspection == null) return NotFound();
        if (inspection.DeliveryLotId != null || await db.MaterialReturns.AnyAsync(x => x.QualityInspectionId == id))
        {
            TempData["Error"] = "Phiếu đã liên kết với lô hoặc đổi trả và cần được giữ để truy xuất.";
            return RedirectToAction(nameof(InspectionDetails), new { id });
        }
        db.QualityInspections.Remove(inspection);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return RedirectToAction(nameof(Inspections));
    }
    private async Task FillInspection(){ViewBag.Orders=await db.PurchaseOrders.Include(x=>x.Supplier).Include(x=>x.Material).Where(x=>x.DeliveredDate!=null).OrderByDescending(x=>x.OrderDate).ToListAsync();ViewBag.Materials=await db.Materials.OrderBy(x=>x.Name).ToListAsync();}

    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Contracts(string? q, int? supplierId, string? contractStatus, int page=1){var all=await db.SupplierContracts.ToListAsync();var changed=false;foreach(var c in all){var state=c.Status=="Đã thanh lý"?c.Status:c.EndDate.Date<DateTime.Today?"Hết hạn":c.EndDate.Date<=DateTime.Today.AddDays(30)?"Sắp hết hạn":"Đang hiệu lực";if(c.Status!=state){c.Status=state;c.UpdatedAt=DateTime.Now;changed=true;}}if(changed)await db.SaveChangesAsync();var query=db.SupplierContracts.Include(x=>x.Supplier).AsQueryable();if(!string.IsNullOrWhiteSpace(q))query=query.Where(x=>x.Code.Contains(q)||x.Name.Contains(q)||x.Supplier!.Name.Contains(q));if(supplierId.HasValue)query=query.Where(x=>x.SupplierId==supplierId);if(contractStatus=="active")query=query.Where(x=>x.Status=="Đang hiệu lực");else if(contractStatus=="expiring")query=query.Where(x=>x.Status=="Sắp hết hạn");else if(contractStatus=="expired")query=query.Where(x=>x.Status=="Hết hạn");else if(contractStatus=="terminated")query=query.Where(x=>x.Status=="Đã thanh lý");const int size=20;ViewBag.Q=q;ViewBag.SupplierId=supplierId;ViewBag.ContractStatus=contractStatus;ViewBag.Suppliers=await db.Suppliers.OrderBy(x=>x.Name).ToListAsync();var total=await query.CountAsync();return View(new PagedResult<SupplierContract>{Items=await query.OrderBy(x=>x.EndDate).Skip((Math.Max(1,page)-1)*size).Take(size).ToListAsync(),Page=Math.Max(1,page),PageSize=size,TotalItems=total});}
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> ContractCreate(bool sample=false){ViewBag.Suppliers=await db.Suppliers.Where(x=>x.Active).ToListAsync();var model=new SupplierContract{StartDate=DateTime.Today,EndDate=DateTime.Today.AddYears(1)};if(sample){model.Code="HD-MAU-"+DateTime.Today.ToString("yyyyMMdd");model.Name="Mẫu hợp đồng cung cấp vật liệu (6 tháng)";model.SupplierId=((List<Supplier>)ViewBag.Suppliers).FirstOrDefault()?.Id??0;model.EndDate=DateTime.Today.AddMonths(6);model.Value=10000000;model.PaymentTerms="Ví dụ: thanh toán trong vòng 15 ngày sau khi nghiệm thu. Hãy thay bằng điều khoản đã ký.";}ViewBag.Sample=sample;return View("ContractForm",model);}
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> ContractEdit(int id){var x=await db.SupplierContracts.FindAsync(id);if(x==null)return NotFound();ViewBag.Suppliers=await db.Suppliers.ToListAsync();return View("ContractForm",x);}
    [Authorize(Roles = "Admin"), HttpPost, ValidateAntiForgeryToken] public async Task<IActionResult> ContractSave(SupplierContract model,IFormFile? document){if(model.EndDate<model.StartDate)ModelState.AddModelError(nameof(model.EndDate),"Ngày kết thúc phải sau ngày bắt đầu.");if(document is {Length:>0}){var ext=Path.GetExtension(document.FileName).ToLowerInvariant();if(document.Length>20*1024*1024||!new[]{".pdf",".doc",".docx",".jpg",".png"}.Contains(ext))ModelState.AddModelError("document","Chỉ nhận PDF, DOC, DOCX, JPG hoặc PNG, tối đa 20 MB.");else{var dir=Path.Combine(env.WebRootPath,"uploads","contracts");Directory.CreateDirectory(dir);var name=Guid.NewGuid()+ext;await using var fs=System.IO.File.Create(Path.Combine(dir,name));await document.CopyToAsync(fs);model.FilePath="/uploads/contracts/"+name;model.OriginalFileName=Path.GetFileName(document.FileName);}}
      if(!ModelState.IsValid){ViewBag.Suppliers=await db.Suppliers.ToListAsync();return View("ContractForm",model);}var creating=model.Id==0;SupplierContract entity;if(creating){entity=model;db.SupplierContracts.Add(entity);}else{entity=await db.SupplierContracts.FindAsync(model.Id)??throw new InvalidOperationException();var prior=$"Tên: {entity.Name}; giá trị: {entity.Value}; kết thúc: {entity.EndDate:yyyy-MM-dd}";var oldFile=entity.FilePath;var oldName=entity.OriginalFileName;db.Entry(entity).CurrentValues.SetValues(model);if(model.FilePath==null){entity.FilePath=oldFile;entity.OriginalFileName=oldName;}entity.UpdatedAt=DateTime.Now;db.ContractChangeLogs.Add(new ContractChangeLog{Contract=entity,Action="Cập nhật",Details=prior,ChangedBy=User.Identity?.Name??""});}await db.SaveChangesAsync();if(creating){db.ContractChangeLogs.Add(new ContractChangeLog{ContractId=entity.Id,Action="Tạo",Details=entity.Name,ChangedBy=User.Identity?.Name??""});await db.SaveChangesAsync();}TempData["Success"]="Đã lưu hợp đồng.";return RedirectToAction(nameof(Contracts));}
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> ContractDetails(int id){var x=await db.SupplierContracts.Include(x=>x.Supplier).Include(x=>x.Changes).FirstOrDefaultAsync(x=>x.Id==id);return x==null?NotFound():View(x);}
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> ContractFile(int id){var x=await db.SupplierContracts.FindAsync(id);if(x?.FilePath==null)return NotFound();var full=Path.Combine(env.WebRootPath,x.FilePath.TrimStart('/').Replace('/',Path.DirectorySeparatorChar));if(!System.IO.File.Exists(full))return NotFound();return PhysicalFile(full,"application/octet-stream",x.OriginalFileName??Path.GetFileName(full));}
    [Authorize(Roles="Admin"),HttpPost,ValidateAntiForgeryToken]public async Task<IActionResult> ContractTerminate(int id){var x=await db.SupplierContracts.FindAsync(id);if(x==null)return NotFound();x.Status="Đã thanh lý";x.UpdatedAt=DateTime.Now;db.ContractChangeLogs.Add(new ContractChangeLog{ContractId=id,Action="Thanh lý",ChangedBy=User.Identity?.Name??""});await db.SaveChangesAsync();return RedirectToAction(nameof(ContractDetails),new{id});}

    public async Task<IActionResult> Requests(string? status,int? requesterId,DateTime? from,DateTime? to,int page=1){var query=db.PurchaseRequests.Include(x=>x.RequestedBy).Include(x=>x.ReviewedBy).Include(x=>x.SuggestedSupplier).AsQueryable();if(User.IsInRole("Nhân viên"))query=query.Where(x=>x.RequestedById==UserId);if(!string.IsNullOrEmpty(status))query=query.Where(x=>x.Status==status);if(requesterId.HasValue)query=query.Where(x=>x.RequestedById==requesterId);if(from.HasValue)query=query.Where(x=>x.RequestedAt>=from);if(to.HasValue)query=query.Where(x=>x.RequestedAt<to.Value.AddDays(1));const int size=20;ViewBag.Status=status;ViewBag.Users=await db.Users.ToListAsync();var total=await query.CountAsync();return View(new PagedResult<PurchaseRequest>{Items=await query.OrderByDescending(x=>x.RequestedAt).Skip((Math.Max(1,page)-1)*size).Take(size).ToListAsync(),Page=Math.Max(1,page),PageSize=size,TotalItems=total});}
    public async Task<IActionResult> RequestCreate(bool sample=false){await FillRequest();var model=new PurchaseRequest();if(sample){var m=await db.Materials.OrderBy(x=>x.Name).FirstOrDefaultAsync();if(m!=null){model.MaterialId=m.Id;model.MaterialName=m.Name;model.MaterialGroup=m.Group;model.Unit=m.Unit;}model.Quantity=200;model.EstimatedUnitPrice=95000;model.SuggestedSupplierId=await db.Suppliers.Where(x=>x.Active).Select(x=>(int?)x.Id).FirstOrDefaultAsync();model.Reason="Mẫu tham khảo: bổ sung tồn kho trước kế hoạch thi công. Hãy chỉnh theo nhu cầu thật.";}ViewBag.Sample=sample;return View("RequestForm",model);}
    [HttpPost,ValidateAntiForgeryToken]public async Task<IActionResult> RequestSave(PurchaseRequest model){if(model.SuggestedSupplierId.HasValue&&!await db.Suppliers.AnyAsync(x=>x.Id==model.SuggestedSupplierId&&x.Active))ModelState.AddModelError(nameof(model.SuggestedSupplierId),"Nhà cung cấp không hợp lệ.");if(!ModelState.IsValid){await FillRequest();return View("RequestForm",model);}model.Code="YCM"+DateTime.Now.ToString("yyMMddHHmmssfff");model.RequestedById=UserId;model.Status="Chờ phê duyệt";model.RequestedAt=DateTime.Now;db.PurchaseRequests.Add(model);await db.SaveChangesAsync();TempData["Success"]="Đã gửi yêu cầu mua hàng.";return RedirectToAction(nameof(Requests));}
    [Authorize(Roles="Admin"),HttpPost,ValidateAntiForgeryToken]public async Task<IActionResult> RequestReview(int id,string decision,string? reason){var x=await db.PurchaseRequests.FindAsync(id);if(x==null)return NotFound();if(x.Status!="Chờ phê duyệt")return BadRequest();if(decision=="reject"&&string.IsNullOrWhiteSpace(reason)){TempData["Error"]="Cần nhập lý do từ chối.";return RedirectToAction(nameof(Requests));}if(decision!="approve"&&decision!="reject")return BadRequest();x.Status=decision=="approve"?"Đã phê duyệt":"Đã từ chối";x.RejectionReason=decision=="reject"?reason!.Trim():null;x.ReviewedById=UserId;x.ReviewedAt=DateTime.Now;await db.SaveChangesAsync();TempData["Success"]="Đã cập nhật quyết định.";return RedirectToAction(nameof(Requests));}
    private async Task FillRequest(){ViewBag.Materials=await db.Materials.ToListAsync();ViewBag.Groups=await db.MaterialGroups.ToListAsync();ViewBag.Suppliers=await db.Suppliers.Where(x=>x.Active).ToListAsync();}

    private static readonly string[] PresetCriteriaCodes = ["PRICE", "QUALITY", "ONTIME", "QUANTITY", "SERVICE"];

    private static readonly (string Key, string Label, decimal[] Weights)[] CriteriaPresets =
    [
        ("balanced", "Cân bằng", [30, 30, 25, 10, 5]),
        ("price", "Ưu tiên giá", [45, 25, 15, 10, 5]),
        ("quality", "Ưu tiên chất lượng", [20, 45, 20, 10, 5]),
        ("delivery", "Ưu tiên giao đúng hạn", [20, 25, 40, 10, 5])
    ];

    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Criteria()
    {
        var criteria = await db.EvaluationCriteria.OrderBy(x => x.Id).ToListAsync();
        var activeWeights = criteria.Where(x => x.Active).ToDictionary(x => x.Code, x => x.Weight);
        ViewBag.CriteriaPresets = CriteriaPresets.Select(preset => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem
        {
            Value = preset.Key,
            Text = preset.Label,
            Selected = activeWeights.Count == PresetCriteriaCodes.Length && PresetCriteriaCodes
                .Select((code, index) => activeWeights.TryGetValue(code, out var weight) && weight == preset.Weights[index])
                .All(matches => matches)
        }).ToList();
        return View(criteria);
    }

    [Authorize(Roles = "Admin"), HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CriteriaApplyPreset(string? preset)
    {
        var selected = CriteriaPresets.FirstOrDefault(option => option.Key == preset);
        if (selected.Weights == null)
        {
            TempData["Error"] = "Hãy chọn một mẫu trọng số hợp lệ.";
            return RedirectToAction(nameof(Criteria));
        }

        var criteria = await db.EvaluationCriteria.ToListAsync();
        var weights = PresetCriteriaCodes.Zip(selected.Weights).ToDictionary(pair => pair.First, pair => pair.Second);
        if (weights.Keys.Except(criteria.Select(criterion => criterion.Code)).Any())
        {
            TempData["Error"] = "Chưa đủ tiêu chí để áp dụng mẫu.";
            return RedirectToAction(nameof(Criteria));
        }

        foreach (var criterion in criteria)
        {
            criterion.Active = weights.TryGetValue(criterion.Code, out var weight);
            if (criterion.Active) criterion.Weight = weight;
        }

        await db.SaveChangesAsync();
        TempData["Success"] = $"Đã áp dụng mẫu trọng số «{selected.Label}».";
        return RedirectToAction(nameof(Criteria));
    }

    [Authorize(Roles="Admin"),HttpPost,ValidateAntiForgeryToken]public async Task<IActionResult> CriteriaSave(int[] id,string[] name,decimal[] weight,string[] description,int[]? active){if(id.Length!=name.Length||id.Length!=weight.Length||id.Length!=description.Length||weight.Any(x=>x<0||x>100)){TempData["Error"]="Trọng số phải hợp lệ.";return RedirectToAction(nameof(Criteria));}var rows=await db.EvaluationCriteria.ToListAsync();for(var i=0;i<id.Length;i++){var x=rows.FirstOrDefault(y=>y.Id==id[i]);if(x==null)continue;x.Name=name[i].Trim();x.Weight=weight[i];x.Description=description[i].Trim();x.Active=active?.Contains(id[i])??false;}if(rows.Where(x=>x.Active).Sum(x=>x.Weight)!=100){TempData["Error"]="Tổng trọng số tiêu chí đang bật phải bằng 100%.";return RedirectToAction(nameof(Criteria));}await db.SaveChangesAsync();TempData["Success"]="Đã lưu bộ tiêu chí.";return RedirectToAction(nameof(Criteria));}
    [Authorize(Roles = "Admin"), HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveEvaluationSnapshots(string? group, DateTime? from, DateTime? to)
    {
        var periodEnd = to?.Date ?? DateTime.Today;
        var periodStart = from?.Date ?? periodEnd.AddMonths(-1);
        if (periodStart > periodEnd)
        {
            TempData["Error"] = "Ngày bắt đầu phải trước hoặc bằng ngày kết thúc.";
            return RedirectToAction("Evaluations", "Management");
        }

        group = string.IsNullOrWhiteSpace(group) ? null : group.Trim();
        var rows = await SupplierScores.Get(db, group, periodStart, periodEnd);
        var scores = rows.Where(row => row.Total.HasValue).ToList();
        foreach (var row in scores)
        {
            db.SupplierEvaluationSnapshots.Add(new SupplierEvaluationSnapshot
            {
                SupplierId = row.Supplier.Id, MaterialGroup = group ?? "Tất cả",
                PeriodStart = periodStart, PeriodEnd = periodEnd, SavedBy = User.Identity?.Name ?? "",
                TotalScore = (decimal)row.Total!.Value,
                CriteriaJson = System.Text.Json.JsonSerializer.Serialize(new
                {
                    row.Price, row.OnTime, row.Quantity, row.Quality, row.Service
                })
            });
        }

        await db.SaveChangesAsync();
        TempData["Success"] = scores.Count > 0 ? $"Đã lưu {scores.Count} kết quả đánh giá." : "Kỳ này chưa có điểm đủ điều kiện để lưu.";
        return RedirectToAction("Evaluations", "Management", new { group, from = periodStart.ToString("yyyy-MM-dd"),
            to = periodEnd.ToString("yyyy-MM-dd") });
    }

    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> EvaluationHistory(string? period = "month")
    {
        var today = DateTime.Today;
        var start = period switch
        {
            "quarter" => new DateTime(today.Year, ((today.Month - 1) / 3) * 3 + 1, 1),
            "year" => new DateTime(today.Year, 1, 1),
            _ => new DateTime(today.Year, today.Month, 1)
        };
        var end = period switch { "quarter" => start.AddMonths(3), "year" => start.AddYears(1), _ => start.AddMonths(1) };
        var entries = db.SupplierEvaluationSnapshots.Where(snapshot => snapshot.PeriodStart < end && snapshot.PeriodEnd >= start);
        var eligible = SupplierScores.CompletedOrders(db.PurchaseOrders);
        ViewBag.Period = period;
        var unsupported = (await entries.Where(snapshot => !eligible.Any(order =>
                order.SupplierId == snapshot.SupplierId && order.OrderDate >= snapshot.PeriodStart.Date
                && order.OrderDate.Date <= snapshot.PeriodEnd.Date
                && (snapshot.MaterialGroup == "Tất cả" || order.Material!.Group == snapshot.MaterialGroup
                    || order.AdditionalLines.Any(line => line.Material!.Group == snapshot.MaterialGroup))))
            .Select(snapshot => snapshot.Id).ToListAsync()).ToHashSet();
        var snapshots = await entries.Include(snapshot => snapshot.Supplier).OrderByDescending(snapshot => snapshot.SavedAt).ToListAsync();
        foreach (var snapshot in snapshots.Where(snapshot => WasSavedWithoutDelivery(snapshot.CriteriaJson)))
            unsupported.Add(snapshot.Id);
        ViewBag.UnsupportedScores = unsupported;
        return View(snapshots);
    }

    private static bool WasSavedWithoutDelivery(string criteriaJson)
    {
        try
        {
            using var document = System.Text.Json.JsonDocument.Parse(criteriaJson);
            var criteria = document.RootElement;
            return criteria.ValueKind == System.Text.Json.JsonValueKind.Object
                && (criteria.TryGetProperty("OnTime", out var onTime) || criteria.TryGetProperty("onTime", out onTime))
                && onTime.ValueKind == System.Text.Json.JsonValueKind.Null;
        }
        catch (System.Text.Json.JsonException)
        {
            return false;
        }
    }

    [HttpGet, Authorize(Roles = "Nhân viên"), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> UnreadNotificationCount() =>
        Json(await db.VisibleNotifications(UserId, isAdmin: false).CountAsync(item => item.ReadAt == null));

    public async Task<IActionResult> Notifications()
    {
        var userId = UserId;
        await RefreshNotifications();
        await SupplierDocumentReminders.RefreshAsync(db, userId);
        if (User.IsInRole("Nhân viên")) await ConsultationNotifications.RefreshAsync(db, userId);
        var notifications = await db.VisibleNotifications(userId, User.IsInRole("Admin"))
            .OrderByDescending(item => item.CreatedAt).ThenByDescending(item => item.Id).Take(200).ToListAsync();
        return View(notifications);
    }
    [HttpPost,ValidateAntiForgeryToken]public async Task<IActionResult> NotificationRead(int id,bool read=true){var x=await db.VisibleNotifications(UserId, User.IsInRole("Admin")).FirstOrDefaultAsync(x=>x.Id==id);if(x==null)return NotFound();x.ReadAt=read?DateTime.Now:null;await db.SaveChangesAsync();return RedirectToAction(nameof(Notifications));}
    private async Task RefreshNotifications(){var uid=UserId;if(uid==0)return;var existing=await db.SystemNotifications.Where(x=>x.UserId==uid).Select(x=>x.NotificationKey).ToListAsync();var keys=existing.ToHashSet();var pending=new List<SystemNotification>();void Add(string key,string title,string msg,string severity,string url){if(keys.Add(key))pending.Add(new SystemNotification{NotificationKey=key,UserId=uid,Title=title,Message=msg,Severity=severity,TargetUrl=url});}
      var orders=await db.PurchaseOrders.Include(x=>x.Supplier).Where(x=>x.Status!="Đã hủy"
          && (x.DeliveredDate==null || x.Status=="Đang giao")).ToListAsync();
      foreach(var o in orders)
      {
          var dateKey = $"{o.Id}-{o.ExpectedDate:yyyyMMdd}";
          var url = "/Operations/OrderTracking/" + o.Id;
          if(o.ExpectedDate.Date<DateTime.Today)Add("late-"+dateKey,"Đơn hàng quá hạn",$"{o.Code} · {o.Supplier!.Name} · hạn {o.ExpectedDate:dd/MM/yyyy}","Cao",url);
          else if(o.ExpectedDate.Date<=DateTime.Today.AddDays(3))Add("due-"+dateKey,"Đơn hàng sắp đến hạn",$"{o.Code} · hạn {o.ExpectedDate:dd/MM/yyyy}","Vừa",url);
      }
      if (User.IsInRole("Admin"))
      {
          var contracts=await db.SupplierContracts.Include(x=>x.Supplier).Where(x=>x.Status!="Đã thanh lý"&&x.EndDate<=DateTime.Today.AddDays(30)).ToListAsync();foreach(var c in contracts)Add("contract-"+c.Id,c.EndDate<DateTime.Today?"Hợp đồng hết hạn":"Hợp đồng sắp hết hạn",$"{c.Code} · {c.Supplier!.Name} · {c.EndDate:dd/MM/yyyy}",c.EndDate<DateTime.Today?"Cao":"Vừa","/Features/ContractDetails/"+c.Id);
      }
      if(User.IsInRole("Admin")){var requests=await db.PurchaseRequests.Where(x=>x.Status=="Chờ phê duyệt").ToListAsync();foreach(var r in requests)Add("request-"+r.Id,"Yêu cầu mua hàng chờ duyệt",r.Code,"Vừa","/Features/Requests");var suspended=await db.UserActivityLogs.Where(x=>x.Action=="Tạm ngưng tài khoản").OrderByDescending(x=>x.Id).Take(30).ToListAsync();foreach(var a in suspended)Add("suspended-"+a.Id,"Nhân viên bị tạm ngưng",a.Details,"Cao","/Account/Users");var rankings=await SupplierScores.Get(db);foreach(var r in rankings.Where(x=>x.Total.HasValue&&x.Total.Value<65))Add("low-score-"+r.Supplier.Id,"Nhà cung cấp có điểm thấp",$"{r.Supplier.Name} · {r.Total:N1}/100","Cao","/Management/Evaluations");}
      var decisions=await db.PurchaseRequests.Where(x=>x.RequestedById==uid&&x.Status!="Chờ phê duyệt"&&x.ReviewedAt>=DateTime.Today.AddDays(-14)).ToListAsync();foreach(var r in decisions)Add("decision-"+r.Id,"Kết quả yêu cầu mua hàng",$"{r.Code} · {r.Status} {r.RejectionReason}",r.Status=="Đã từ chối"?"Cao":"Thông tin","/Features/Requests");
      var lateOrders=await db.PurchaseOrders.Where(x=>x.DeliveredDate.HasValue&&x.OrderDate>=DateTime.Today.AddDays(-90)).GroupBy(x=>x.SupplierId).Select(g=>new{SupplierId=g.Key,Total=g.Count(),Late=g.Count(x=>x.DeliveredDate!.Value.Date>x.ExpectedDate.Date)}).Where(x=>x.Total>=3&&x.Late*100>=x.Total*30).ToListAsync();foreach(var x in lateOrders)Add("late-rate-"+x.SupplierId,"Tỷ lệ giao trễ cao",$"Nhà cung cấp ID {x.SupplierId}: {x.Late}/{x.Total} đơn trong 90 ngày","Cao","/Management/Evaluations");
      var failed=await db.QualityInspections.Include(x=>x.PurchaseOrder).Where(x=>x.Outcome!="Đạt").ToListAsync();foreach(var i in failed)Add("quality-"+i.Id,"Kiểm tra chất lượng cần xử lý",$"{i.PurchaseOrder!.Code} · {i.Outcome}","Cao","/Features/InspectionDetails/"+i.Id);if(pending.Count>0){db.SystemNotifications.AddRange(pending);await db.SaveChangesAsync();}}
}

public record PricePoint(DateTime Date,string Supplier,string OrderCode,decimal Price,string Unit);
