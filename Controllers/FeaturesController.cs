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
    public async Task<IActionResult> PriceComparison(int? materialId, DateTime? from, DateTime? to, int? supplierId)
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
        ViewBag.Suppliers = await db.Suppliers.OrderBy(x => x.Name).ToListAsync();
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
        var order = await db.PurchaseOrders.Include(x=>x.AdditionalLines).FirstOrDefaultAsync(x=>x.Id==model.PurchaseOrderId); if (order == null) ModelState.AddModelError(nameof(model.PurchaseOrderId), "Đơn hàng không tồn tại.");
        if (model.InspectorId == 0) model.InspectorId = UserId;
        string? evidenceExt=null;if (evidence is { Length: > 0 }) { evidenceExt=Path.GetExtension(evidence.FileName).ToLowerInvariant(); if (evidence.Length > 5*1024*1024 || !new[]{".jpg",".jpeg",".png",".webp"}.Contains(evidenceExt)) ModelState.AddModelError("evidence", "Ảnh phải là JPG, PNG hoặc WEBP, tối đa 5 MB."); }
        model.Outcome = model.RejectedQuantity == 0 ? "Đạt" : model.AcceptedQuantity == 0 ? "Không đạt" : "Đạt một phần"; model.InspectedAt=DateTime.Now;
        if(order!=null){var line=model.PurchaseOrderLineId.HasValue?order.AdditionalLines.FirstOrDefault(x=>x.Id==model.PurchaseOrderLineId.Value):null;var expected=line?.ReceivedQuantity??order.ReceivedQuantity;var expectedMaterial=line?.MaterialId??order.MaterialId;if(model.PurchaseOrderLineId.HasValue&&line==null)ModelState.AddModelError(nameof(model.PurchaseOrderLineId),"Dòng vật liệu không thuộc đơn hàng.");if(model.MaterialId!=expectedMaterial)ModelState.AddModelError(nameof(model.MaterialId),"Vật liệu không khớp với đơn hàng đã chọn.");if(model.QuantityReceived>expected)ModelState.AddModelError(nameof(model.QuantityReceived),"Số lượng kiểm tra không vượt quá lượng đã nhận thực tế.");}
        if (!ModelState.IsValid) { await FillInspection(); ViewBag.Sample="partial";return View("InspectionForm",model); }
        if(evidence is {Length:>0}){var dir=Path.Combine(env.WebRootPath,"uploads","quality");Directory.CreateDirectory(dir);var name=Guid.NewGuid()+evidenceExt;await using var fs=System.IO.File.Create(Path.Combine(dir,name));await evidence.CopyToAsync(fs);model.ImagePath="/uploads/quality/"+name;}
        model.MaterialId = model.MaterialId == 0 ? order!.MaterialId : model.MaterialId;model.InspectorId=UserId;QualityInspection target;if(model.Id==0){target=model;db.QualityInspections.Add(target);}else{target=await db.QualityInspections.FindAsync(model.Id)??throw new InvalidOperationException();var oldPath=target.ImagePath;db.Entry(target).CurrentValues.SetValues(model);target.InspectorId=UserId;if(model.ImagePath==null)target.ImagePath=oldPath;} if (order != null && model.PurchaseOrderLineId == null) order.Quality = model.Outcome;
        await db.SaveChangesAsync(); TempData["Success"]="Đã lưu phiếu kiểm tra chất lượng."; return RedirectToAction(nameof(Inspections));
    }
    public async Task<IActionResult> InspectionDetails(int id){var x=await db.QualityInspections.Include(x=>x.PurchaseOrder).ThenInclude(x=>x!.Supplier).Include(x=>x.Material).Include(x=>x.Inspector).FirstOrDefaultAsync(x=>x.Id==id);return x==null?NotFound():View(x);}
    public async Task<IActionResult> InspectionEdit(int id){var x=await db.QualityInspections.FindAsync(id);if(x==null)return NotFound();await FillInspection();return View("InspectionForm",x);}
    [Authorize(Roles="Admin"),HttpPost,ValidateAntiForgeryToken] public async Task<IActionResult> InspectionDelete(int id) { var row=await db.QualityInspections.FindAsync(id);if(row!=null){db.QualityInspections.Remove(row);await db.SaveChangesAsync();}return RedirectToAction(nameof(Inspections)); }
    private async Task FillInspection(){ViewBag.Orders=await db.PurchaseOrders.Include(x=>x.Supplier).Include(x=>x.Material).Where(x=>x.DeliveredDate!=null).OrderByDescending(x=>x.OrderDate).ToListAsync();ViewBag.Materials=await db.Materials.OrderBy(x=>x.Name).ToListAsync();}

    public async Task<IActionResult> Contracts(string? q, int? supplierId, string? contractStatus, int page=1){var all=await db.SupplierContracts.ToListAsync();var changed=false;foreach(var c in all){var state=c.Status=="Đã thanh lý"?c.Status:c.EndDate.Date<DateTime.Today?"Hết hạn":c.EndDate.Date<=DateTime.Today.AddDays(30)?"Sắp hết hạn":"Đang hiệu lực";if(c.Status!=state){c.Status=state;c.UpdatedAt=DateTime.Now;changed=true;}}if(changed)await db.SaveChangesAsync();var query=db.SupplierContracts.Include(x=>x.Supplier).AsQueryable();if(!string.IsNullOrWhiteSpace(q))query=query.Where(x=>x.Code.Contains(q)||x.Name.Contains(q)||x.Supplier!.Name.Contains(q));if(supplierId.HasValue)query=query.Where(x=>x.SupplierId==supplierId);if(contractStatus=="active")query=query.Where(x=>x.Status=="Đang hiệu lực");else if(contractStatus=="expiring")query=query.Where(x=>x.Status=="Sắp hết hạn");else if(contractStatus=="expired")query=query.Where(x=>x.Status=="Hết hạn");else if(contractStatus=="terminated")query=query.Where(x=>x.Status=="Đã thanh lý");const int size=20;ViewBag.Q=q;ViewBag.SupplierId=supplierId;ViewBag.ContractStatus=contractStatus;ViewBag.Suppliers=await db.Suppliers.OrderBy(x=>x.Name).ToListAsync();var total=await query.CountAsync();return View(new PagedResult<SupplierContract>{Items=await query.OrderBy(x=>x.EndDate).Skip((Math.Max(1,page)-1)*size).Take(size).ToListAsync(),Page=Math.Max(1,page),PageSize=size,TotalItems=total});}
    public async Task<IActionResult> ContractCreate(bool sample=false){ViewBag.Suppliers=await db.Suppliers.Where(x=>x.Active).ToListAsync();var model=new SupplierContract{StartDate=DateTime.Today,EndDate=DateTime.Today.AddYears(1)};if(sample){model.Code="HD-MAU-"+DateTime.Today.ToString("yyyyMMdd");model.Name="Mẫu hợp đồng cung cấp vật liệu (6 tháng)";model.SupplierId=((List<Supplier>)ViewBag.Suppliers).FirstOrDefault()?.Id??0;model.EndDate=DateTime.Today.AddMonths(6);model.Value=10000000;model.PaymentTerms="Ví dụ: thanh toán trong vòng 15 ngày sau khi nghiệm thu. Hãy thay bằng điều khoản đã ký.";}ViewBag.Sample=sample;return View("ContractForm",model);}
    public async Task<IActionResult> ContractEdit(int id){var x=await db.SupplierContracts.FindAsync(id);if(x==null)return NotFound();ViewBag.Suppliers=await db.Suppliers.ToListAsync();return View("ContractForm",x);}
    [HttpPost,ValidateAntiForgeryToken] public async Task<IActionResult> ContractSave(SupplierContract model,IFormFile? document){if(model.EndDate<model.StartDate)ModelState.AddModelError(nameof(model.EndDate),"Ngày kết thúc phải sau ngày bắt đầu.");if(document is {Length:>0}){var ext=Path.GetExtension(document.FileName).ToLowerInvariant();if(document.Length>20*1024*1024||!new[]{".pdf",".doc",".docx",".jpg",".png"}.Contains(ext))ModelState.AddModelError("document","Chỉ nhận PDF, DOC, DOCX, JPG hoặc PNG, tối đa 20 MB.");else{var dir=Path.Combine(env.WebRootPath,"uploads","contracts");Directory.CreateDirectory(dir);var name=Guid.NewGuid()+ext;await using var fs=System.IO.File.Create(Path.Combine(dir,name));await document.CopyToAsync(fs);model.FilePath="/uploads/contracts/"+name;model.OriginalFileName=Path.GetFileName(document.FileName);}}
      if(!ModelState.IsValid){ViewBag.Suppliers=await db.Suppliers.ToListAsync();return View("ContractForm",model);}var creating=model.Id==0;SupplierContract entity;if(creating){entity=model;db.SupplierContracts.Add(entity);}else{entity=await db.SupplierContracts.FindAsync(model.Id)??throw new InvalidOperationException();var prior=$"Tên: {entity.Name}; giá trị: {entity.Value}; kết thúc: {entity.EndDate:yyyy-MM-dd}";var oldFile=entity.FilePath;var oldName=entity.OriginalFileName;db.Entry(entity).CurrentValues.SetValues(model);if(model.FilePath==null){entity.FilePath=oldFile;entity.OriginalFileName=oldName;}entity.UpdatedAt=DateTime.Now;db.ContractChangeLogs.Add(new ContractChangeLog{Contract=entity,Action="Cập nhật",Details=prior,ChangedBy=User.Identity?.Name??""});}await db.SaveChangesAsync();if(creating){db.ContractChangeLogs.Add(new ContractChangeLog{ContractId=entity.Id,Action="Tạo",Details=entity.Name,ChangedBy=User.Identity?.Name??""});await db.SaveChangesAsync();}TempData["Success"]="Đã lưu hợp đồng.";return RedirectToAction(nameof(Contracts));}
    public async Task<IActionResult> ContractDetails(int id){var x=await db.SupplierContracts.Include(x=>x.Supplier).Include(x=>x.Changes).FirstOrDefaultAsync(x=>x.Id==id);return x==null?NotFound():View(x);}
    public async Task<IActionResult> ContractFile(int id){var x=await db.SupplierContracts.FindAsync(id);if(x?.FilePath==null)return NotFound();var full=Path.Combine(env.WebRootPath,x.FilePath.TrimStart('/').Replace('/',Path.DirectorySeparatorChar));if(!System.IO.File.Exists(full))return NotFound();return PhysicalFile(full,"application/octet-stream",x.OriginalFileName??Path.GetFileName(full));}
    [Authorize(Roles="Admin"),HttpPost,ValidateAntiForgeryToken]public async Task<IActionResult> ContractTerminate(int id){var x=await db.SupplierContracts.FindAsync(id);if(x==null)return NotFound();x.Status="Đã thanh lý";x.UpdatedAt=DateTime.Now;db.ContractChangeLogs.Add(new ContractChangeLog{ContractId=id,Action="Thanh lý",ChangedBy=User.Identity?.Name??""});await db.SaveChangesAsync();return RedirectToAction(nameof(ContractDetails),new{id});}

    public async Task<IActionResult> Requests(string? status,int? requesterId,DateTime? from,DateTime? to,int page=1){var query=db.PurchaseRequests.Include(x=>x.RequestedBy).Include(x=>x.ReviewedBy).Include(x=>x.SuggestedSupplier).AsQueryable();if(User.IsInRole("Nhân viên"))query=query.Where(x=>x.RequestedById==UserId);if(!string.IsNullOrEmpty(status))query=query.Where(x=>x.Status==status);if(requesterId.HasValue)query=query.Where(x=>x.RequestedById==requesterId);if(from.HasValue)query=query.Where(x=>x.RequestedAt>=from);if(to.HasValue)query=query.Where(x=>x.RequestedAt<to.Value.AddDays(1));const int size=20;ViewBag.Status=status;ViewBag.Users=await db.Users.ToListAsync();var total=await query.CountAsync();return View(new PagedResult<PurchaseRequest>{Items=await query.OrderByDescending(x=>x.RequestedAt).Skip((Math.Max(1,page)-1)*size).Take(size).ToListAsync(),Page=Math.Max(1,page),PageSize=size,TotalItems=total});}
    public async Task<IActionResult> RequestCreate(bool sample=false){await FillRequest();var model=new PurchaseRequest();if(sample){var m=await db.Materials.OrderBy(x=>x.Name).FirstOrDefaultAsync();if(m!=null){model.MaterialId=m.Id;model.MaterialName=m.Name;model.MaterialGroup=m.Group;model.Unit=m.Unit;}model.Quantity=200;model.EstimatedUnitPrice=95000;model.SuggestedSupplierId=await db.Suppliers.Where(x=>x.Active).Select(x=>(int?)x.Id).FirstOrDefaultAsync();model.Reason="Mẫu tham khảo: bổ sung tồn kho trước kế hoạch thi công. Hãy chỉnh theo nhu cầu thật.";}ViewBag.Sample=sample;return View("RequestForm",model);}
    [HttpPost,ValidateAntiForgeryToken]public async Task<IActionResult> RequestSave(PurchaseRequest model){if(model.SuggestedSupplierId.HasValue&&!await db.Suppliers.AnyAsync(x=>x.Id==model.SuggestedSupplierId&&x.Active))ModelState.AddModelError(nameof(model.SuggestedSupplierId),"Nhà cung cấp không hợp lệ.");if(!ModelState.IsValid){await FillRequest();return View("RequestForm",model);}model.Code="YCM"+DateTime.Now.ToString("yyMMddHHmmssfff");model.RequestedById=UserId;model.Status="Chờ phê duyệt";model.RequestedAt=DateTime.Now;db.PurchaseRequests.Add(model);await db.SaveChangesAsync();TempData["Success"]="Đã gửi yêu cầu mua hàng.";return RedirectToAction(nameof(Requests));}
    [Authorize(Roles="Admin"),HttpPost,ValidateAntiForgeryToken]public async Task<IActionResult> RequestReview(int id,string decision,string? reason){var x=await db.PurchaseRequests.FindAsync(id);if(x==null)return NotFound();if(x.Status!="Chờ phê duyệt")return BadRequest();if(decision=="reject"&&string.IsNullOrWhiteSpace(reason)){TempData["Error"]="Cần nhập lý do từ chối.";return RedirectToAction(nameof(Requests));}if(decision!="approve"&&decision!="reject")return BadRequest();x.Status=decision=="approve"?"Đã phê duyệt":"Đã từ chối";x.RejectionReason=decision=="reject"?reason!.Trim():null;x.ReviewedById=UserId;x.ReviewedAt=DateTime.Now;await db.SaveChangesAsync();TempData["Success"]="Đã cập nhật quyết định.";return RedirectToAction(nameof(Requests));}
    private async Task FillRequest(){ViewBag.Materials=await db.Materials.ToListAsync();ViewBag.Groups=await db.MaterialGroups.ToListAsync();ViewBag.Suppliers=await db.Suppliers.Where(x=>x.Active).ToListAsync();}

    [Authorize(Roles="Admin")] public async Task<IActionResult> Criteria(){return View(await db.EvaluationCriteria.OrderBy(x=>x.Id).ToListAsync());}
    [Authorize(Roles="Admin"),HttpPost,ValidateAntiForgeryToken]public async Task<IActionResult> CriteriaSave(int[] id,string[] name,decimal[] weight,string[] description,int[]? active){if(id.Length!=name.Length||id.Length!=weight.Length||id.Length!=description.Length||weight.Any(x=>x<0||x>100)){TempData["Error"]="Trọng số phải hợp lệ.";return RedirectToAction(nameof(Criteria));}var rows=await db.EvaluationCriteria.ToListAsync();for(var i=0;i<id.Length;i++){var x=rows.FirstOrDefault(y=>y.Id==id[i]);if(x==null)continue;x.Name=name[i].Trim();x.Weight=weight[i];x.Description=description[i].Trim();x.Active=active?.Contains(id[i])??false;}if(rows.Where(x=>x.Active).Sum(x=>x.Weight)!=100){TempData["Error"]="Tổng trọng số tiêu chí đang bật phải bằng 100%.";return RedirectToAction(nameof(Criteria));}await db.SaveChangesAsync();TempData["Success"]="Đã lưu bộ tiêu chí.";return RedirectToAction(nameof(Criteria));}
    [Authorize(Roles="Admin")]public async Task<IActionResult> SaveEvaluationSnapshots(DateTime? from,DateTime? to){var rows=await SupplierScores.Get(db,null,from,to);foreach(var x in rows.Where(x=>x.Total.HasValue)){db.SupplierEvaluationSnapshots.Add(new SupplierEvaluationSnapshot{SupplierId=x.Supplier.Id,MaterialGroup="Tất cả",PeriodStart=from?.Date??DateTime.Today.AddMonths(-1),PeriodEnd=to?.Date??DateTime.Today,SavedBy=User.Identity?.Name??"",TotalScore=(decimal)x.Total!.Value,CriteriaJson=System.Text.Json.JsonSerializer.Serialize(new{price=x.Price,onTime=x.OnTime,quantity=x.Quantity,quality=x.Quality})});}await db.SaveChangesAsync();TempData["Success"]=$"Đã lưu {rows.Count(x=>x.Total.HasValue)} kết quả đánh giá.";return RedirectToAction("Evaluations","Management",new{from=from?.ToString("yyyy-MM-dd"),to=to?.ToString("yyyy-MM-dd")});}
    [Authorize(Roles="Admin")]public async Task<IActionResult> EvaluationHistory(string? period="month"){var today=DateTime.Today;var start=period switch{"quarter"=>new DateTime(today.Year,((today.Month-1)/3)*3+1,1),"year"=>new DateTime(today.Year,1,1),_=>new DateTime(today.Year,today.Month,1)};var end=period switch{"quarter"=>start.AddMonths(3),"year"=>start.AddYears(1),_=>start.AddMonths(1)};ViewBag.Period=period;return View(await db.SupplierEvaluationSnapshots.Include(x=>x.Supplier).Where(x=>x.PeriodStart<end&&x.PeriodEnd>=start).OrderByDescending(x=>x.SavedAt).ToListAsync());}
    public async Task<IActionResult> Notifications(){await RefreshNotifications();var uid=UserId;return View(await db.SystemNotifications.Where(x=>x.UserId==uid).OrderByDescending(x=>x.CreatedAt).Take(200).ToListAsync());}
    [HttpPost,ValidateAntiForgeryToken]public async Task<IActionResult> NotificationRead(int id,bool read=true){var x=await db.SystemNotifications.FirstOrDefaultAsync(x=>x.Id==id&&x.UserId==UserId);if(x==null)return NotFound();x.ReadAt=read?DateTime.Now:null;await db.SaveChangesAsync();return RedirectToAction(nameof(Notifications));}
    private async Task RefreshNotifications(){var uid=UserId;if(uid==0)return;var existing=await db.SystemNotifications.Where(x=>x.UserId==uid).Select(x=>x.NotificationKey).ToListAsync();var keys=existing.ToHashSet();var pending=new List<SystemNotification>();void Add(string key,string title,string msg,string severity,string url){if(keys.Add(key))pending.Add(new SystemNotification{NotificationKey=key,UserId=uid,Title=title,Message=msg,Severity=severity,TargetUrl=url});}
      var orders=await db.PurchaseOrders.Include(x=>x.Supplier).Where(x=>x.DeliveredDate==null&&x.Status!="Đã hủy").ToListAsync();foreach(var o in orders){if(o.ExpectedDate.Date<DateTime.Today)Add("late-"+o.Id,"Đơn hàng quá hạn",$"{o.Code} · {o.Supplier!.Name}","Cao","/Management/Deliveries");else if(o.ExpectedDate.Date<=DateTime.Today.AddDays(3))Add("due-"+o.Id,"Đơn hàng sắp đến hạn",$"{o.Code} · hạn {o.ExpectedDate:dd/MM/yyyy}","Vừa","/Management/Deliveries");}
      var contracts=await db.SupplierContracts.Include(x=>x.Supplier).Where(x=>x.Status!="Đã thanh lý"&&x.EndDate<=DateTime.Today.AddDays(30)).ToListAsync();foreach(var c in contracts)Add("contract-"+c.Id,c.EndDate<DateTime.Today?"Hợp đồng hết hạn":"Hợp đồng sắp hết hạn",$"{c.Code} · {c.Supplier!.Name} · {c.EndDate:dd/MM/yyyy}",c.EndDate<DateTime.Today?"Cao":"Vừa","/Features/ContractDetails/"+c.Id);
      if(User.IsInRole("Admin")){var requests=await db.PurchaseRequests.Where(x=>x.Status=="Chờ phê duyệt").ToListAsync();foreach(var r in requests)Add("request-"+r.Id,"Yêu cầu mua hàng chờ duyệt",r.Code,"Vừa","/Features/Requests");var suspended=await db.UserActivityLogs.Where(x=>x.Action=="Tạm ngưng tài khoản").OrderByDescending(x=>x.Id).Take(30).ToListAsync();foreach(var a in suspended)Add("suspended-"+a.Id,"Nhân viên bị tạm ngưng",a.Details,"Cao","/Account/Users");var rankings=await SupplierScores.Get(db);foreach(var r in rankings.Where(x=>x.Total.HasValue&&x.Total.Value<65))Add("low-score-"+r.Supplier.Id,"Nhà cung cấp có điểm thấp",$"{r.Supplier.Name} · {r.Total:N1}/100","Cao","/Management/Evaluations");}
      var decisions=await db.PurchaseRequests.Where(x=>x.RequestedById==uid&&x.Status!="Chờ phê duyệt"&&x.ReviewedAt>=DateTime.Today.AddDays(-14)).ToListAsync();foreach(var r in decisions)Add("decision-"+r.Id,"Kết quả yêu cầu mua hàng",$"{r.Code} · {r.Status} {r.RejectionReason}",r.Status=="Đã từ chối"?"Cao":"Thông tin","/Features/Requests");
      var lateOrders=await db.PurchaseOrders.Where(x=>x.DeliveredDate.HasValue&&x.OrderDate>=DateTime.Today.AddDays(-90)).GroupBy(x=>x.SupplierId).Select(g=>new{SupplierId=g.Key,Total=g.Count(),Late=g.Count(x=>x.DeliveredDate!.Value.Date>x.ExpectedDate.Date)}).Where(x=>x.Total>=3&&x.Late*100>=x.Total*30).ToListAsync();foreach(var x in lateOrders)Add("late-rate-"+x.SupplierId,"Tỷ lệ giao trễ cao",$"Nhà cung cấp ID {x.SupplierId}: {x.Late}/{x.Total} đơn trong 90 ngày","Cao","/Management/Evaluations");
      var failed=await db.QualityInspections.Include(x=>x.PurchaseOrder).Where(x=>x.Outcome!="Đạt").ToListAsync();foreach(var i in failed)Add("quality-"+i.Id,"Kiểm tra chất lượng cần xử lý",$"{i.PurchaseOrder!.Code} · {i.Outcome}","Cao","/Features/Inspections");if(pending.Count>0){db.SystemNotifications.AddRange(pending);await db.SaveChangesAsync();}}
}

public record PricePoint(DateTime Date,string Supplier,string OrderCode,decimal Price,string Unit);
