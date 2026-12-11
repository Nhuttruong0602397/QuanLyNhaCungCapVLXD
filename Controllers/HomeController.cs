using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using QuanLyNhaCungCapVLXD.Data;
using QuanLyNhaCungCapVLXD.Models;
using System.Diagnostics;
namespace QuanLyNhaCungCapVLXD.Controllers;
 [Authorize]
public class HomeController(AppDbContext db) : Controller {
 public async Task<IActionResult> Index() { ViewBag.SupplierCount=await db.Suppliers.CountAsync(x=>x.Active); ViewBag.OrderCount=await db.PurchaseOrders.CountAsync(); var orders=await db.PurchaseOrders.Include(x=>x.Supplier).Include(x=>x.Material).Include(x=>x.AdditionalLines).OrderByDescending(x=>x.OrderDate).Take(8).ToListAsync(); ViewBag.Orders=orders; var delivered=await db.PurchaseOrders.Where(x=>x.DeliveredDate.HasValue).Select(x=>new{x.ExpectedDate,x.DeliveredDate}).ToListAsync(); ViewBag.OnTime=delivered.Count==0?0:Math.Round(100d*delivered.Count(x=>x.DeliveredDate!.Value.Date<=x.ExpectedDate.Date)/delivered.Count); var inspected=await db.PurchaseOrders.Where(x=>x.Quality=="Đạt yêu cầu"||x.Quality=="Không đạt").Select(x=>x.Quality).ToListAsync(); ViewBag.Quality=inspected.Count==0?0:Math.Round(100d*inspected.Count(x=>x=="Đạt yêu cầu")/inspected.Count); ViewBag.OnTimeOrders=await db.PurchaseOrders.CountAsync(x=>x.Status=="Đã giao");ViewBag.LateOrders=await db.PurchaseOrders.CountAsync(x=>x.Status=="Giao trễ");ViewBag.InTransitOrders=await db.PurchaseOrders.CountAsync(x=>x.Status=="Đang giao"||x.Status=="Đang xử lý");ViewBag.Rankings=User.IsInRole("Admin")?await SupplierScores.Get(db):new List<ScoreRow>(); return View(); }
 [AllowAnonymous,ResponseCache(Duration=0,Location=ResponseCacheLocation.None,NoStore=true)] public IActionResult Error()=>View(new ErrorViewModel{RequestId=Activity.Current?.Id??HttpContext.TraceIdentifier});
}
public static class SupplierScores {
 public static async Task<List<ScoreRow>> Get(AppDbContext db,string? group=null,DateTime? from=null,DateTime? to=null) {
  var query=db.PurchaseOrders.Include(o=>o.Supplier).Include(o=>o.Material).Include(o=>o.AdditionalLines).ThenInclude(l=>l.Material).AsQueryable();
  if(!string.IsNullOrWhiteSpace(group)) query=query.Where(o=>o.Material!.Group==group);if(from.HasValue)query=query.Where(o=>o.OrderDate>=from.Value.Date);if(to.HasValue)query=query.Where(o=>o.OrderDate<to.Value.Date.AddDays(1));
  var orders=await query.ToListAsync();
  var criteria=await db.EvaluationCriteria.Where(x=>x.Active).ToDictionaryAsync(x=>x.Code,x=>x.Weight);
  var inspections=await db.QualityInspections.Include(x=>x.PurchaseOrder).Where(x=>!from.HasValue||x.InspectedAt>=from.Value.Date).Where(x=>!to.HasValue||x.InspectedAt<to.Value.Date.AddDays(1)).ToListAsync();
  var delivered=orders.Where(o=>o.Status!="Đã hủy"&&o.DeliveredDate.HasValue&&o.ReceivedQuantity>=0&&o.ReceivedQuantity<=o.Quantity).ToList();
  var lineItems=delivered.SelectMany(o=>new[]{new ScoredLine(o.SupplierId,o.MaterialId,o.Quantity,o.ReceivedQuantity,o.UnitPrice)}.Concat(o.AdditionalLines.Select(l=>new ScoredLine(o.SupplierId,l.MaterialId,l.Quantity,l.ReceivedQuantity,l.UnitPrice)))).Where(l=>l.Quantity>0&&l.ReceivedQuantity>=0&&l.ReceivedQuantity<=l.Quantity&&l.UnitPrice>0).ToList();
  var lowestByMaterial=lineItems.GroupBy(l=>l.MaterialId).ToDictionary(g=>g.Key,g=>g.Min(l=>l.UnitPrice));
  var comparableMaterials=lineItems.GroupBy(l=>l.MaterialId).Where(g=>g.Select(l=>l.SupplierId).Distinct().Count()>1).Select(g=>g.Key).ToHashSet();
  return orders.GroupBy(o=>o.Supplier!).Select(g=> {
   var valid=g.Where(o=>delivered.Contains(o)).ToList();
   var supplierLines=lineItems.Where(l=>l.SupplierId==g.Key.Id).ToList();
   var priceOrders=supplierLines.Where(l=>comparableMaterials.Contains(l.MaterialId)).ToList();
   double? price=priceOrders.Count==0?null:priceOrders.Average(l=>(double)(lowestByMaterial[l.MaterialId]/l.UnitPrice)*100);
   double? ontime=valid.Count==0?null:100d*valid.Count(o=>o.DeliveredDate!.Value.Date<=o.ExpectedDate.Date)/valid.Count;
   double? qty=supplierLines.Count==0?null:Math.Min(100d,100d*(double)supplierLines.Sum(l=>l.ReceivedQuantity)/Math.Max(1d,(double)supplierLines.Sum(l=>l.Quantity)));
   var supplierInspections=inspections.Where(i=>i.PurchaseOrder?.SupplierId==g.Key.Id).ToList();
   double? quality=supplierInspections.Count>0?100d*(double)supplierInspections.Sum(i=>i.AcceptedQuantity)/Math.Max(1d,(double)supplierInspections.Sum(i=>i.QuantityReceived)):(valid.Any(o=>o.Quality=="Đạt yêu cầu"||o.Quality=="Không đạt")?100d*valid.Count(o=>o.Quality=="Đạt yêu cầu")/valid.Count(o=>o.Quality=="Đạt yêu cầu"||o.Quality=="Không đạt"):null);
   double? service=supplierInspections.Any(i=>i.ServiceRating.HasValue)?supplierInspections.Where(i=>i.ServiceRating.HasValue).Average(i=>(double)i.ServiceRating!.Value):null;
   var parts=new[]{("PRICE",price),("ONTIME",ontime),("QUANTITY",qty),("QUALITY",quality),("SERVICE",service)}.Where(x=>criteria.TryGetValue(x.Item1,out var w)&&w>0&&x.Item2.HasValue).ToList();
   var weightSum=parts.Sum(x=>(double)criteria[x.Item1]);
   var total=weightSum>0?Math.Round(parts.Sum(x=>x.Item2!.Value*(double)criteria[x.Item1])/weightSum,1):(double?)null;
   return new ScoreRow(g.Key,total,price.HasValue?Math.Round(price.Value,1):null,ontime.HasValue?Math.Round(ontime.Value,1):null,qty.HasValue?Math.Round(qty.Value,1):null,quality.HasValue?Math.Round(quality.Value,1):null,service.HasValue?Math.Round(service.Value,1):null,valid.Count);
  }).OrderByDescending(x=>x.Total.HasValue).ThenByDescending(x=>x.Total).ToList();
 }
}
public record ScoreRow(QuanLyNhaCungCapVLXD.Models.Supplier Supplier,double? Total,double? Price,double? OnTime,double? Quantity,double? Quality,double? Service,int Orders);
public record ScoredLine(int SupplierId,int MaterialId,decimal Quantity,decimal ReceivedQuantity,decimal UnitPrice);
