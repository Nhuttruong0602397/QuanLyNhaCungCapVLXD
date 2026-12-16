using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using QuanLyNhaCungCapVLXD.Data;
using QuanLyNhaCungCapVLXD.Models;
using System.Diagnostics;
namespace QuanLyNhaCungCapVLXD.Controllers;
 [Authorize]
public class HomeController(AppDbContext db) : Controller {
 public async Task<IActionResult> Index() {
  if (User.IsInRole("Khách")) return await GuestDirectory();
 ViewBag.SupplierCount=await db.Suppliers.CountAsync(x=>x.Active); ViewBag.OrderCount=await db.PurchaseOrders.CountAsync(); var orders=await db.PurchaseOrders.Include(x=>x.Supplier).Include(x=>x.Material).Include(x=>x.AdditionalLines).OrderByDescending(x=>x.OrderDate).Take(8).ToListAsync(); ViewBag.Orders=orders; var delivered=await db.PurchaseOrders.Where(x=>x.DeliveredDate.HasValue).Select(x=>new{x.ExpectedDate,x.DeliveredDate}).ToListAsync(); ViewBag.OnTime=delivered.Count==0?0:Math.Round(100d*delivered.Count(x=>x.DeliveredDate!.Value.Date<=x.ExpectedDate.Date)/delivered.Count); var inspected=await db.PurchaseOrders.Where(x=>x.Quality=="Đạt yêu cầu"||x.Quality=="Không đạt").Select(x=>x.Quality).ToListAsync(); ViewBag.Quality=inspected.Count==0?0:Math.Round(100d*inspected.Count(x=>x=="Đạt yêu cầu")/inspected.Count); ViewBag.OnTimeOrders=await db.PurchaseOrders.CountAsync(x=>x.Status=="Đã giao");ViewBag.LateOrders=await db.PurchaseOrders.CountAsync(x=>x.Status=="Giao trễ");ViewBag.InTransitOrders=await db.PurchaseOrders.CountAsync(x=>x.Status=="Đang giao"||x.Status=="Đang xử lý");ViewBag.Rankings=User.IsInRole("Admin")?await SupplierScores.Get(db):new List<ScoreRow>();
  var ordersForComparison = db.PurchaseOrders.Where(order => order.Status != "Đã hủy");
  var mainLines = ordersForComparison.Select(order => new { order.MaterialId, Value = order.Quantity * order.UnitPrice });
  var additionalLines = from line in db.PurchaseOrderLines
                        join order in ordersForComparison on line.PurchaseOrderId equals order.Id
                        select new { line.MaterialId, Value = line.Quantity * line.UnitPrice };
  var totals = mainLines.Concat(additionalLines).GroupBy(line => line.MaterialId)
      .Select(group => new { MaterialId = group.Key, Value = group.Sum(line => line.Value) });
  ViewBag.MaterialComparison = await (
      from total in totals
      join material in db.Materials on total.MaterialId equals material.Id
      where total.Value > 0
      orderby total.Value descending, material.Name, material.Id
      select new MaterialSpendRow(material.Name, total.Value)
  ).Take(8).ToListAsync();
  return View();
 }
    [Authorize(Roles = "Khách")]
    public Task<IActionResult> Catalog(string? section) =>
        GuestDirectory(section is "materials" or "suppliers" ? section : null);

    private async Task<IActionResult> GuestDirectory(string? section = null)
    {
        ViewBag.CatalogSection = section;
        var materials = section == "suppliers" ? new List<Material>() : await db.Materials.AsNoTracking()
            .OrderBy(material => material.Group).ThenBy(material => material.Name).ToListAsync();
        ViewBag.SupplierNames = section == "materials" ? new List<string>() : await db.Suppliers
            .Where(supplier => supplier.Active).OrderBy(supplier => supplier.Name).Select(supplier => supplier.Name).ToListAsync();
        if (section != "suppliers")
        {
            var guestId = int.Parse(User.FindFirst("UserId")!.Value);
            ViewBag.SavedMaterialIds = (await db.SavedMaterials.Where(item => item.GuestId == guestId)
                .Select(item => item.MaterialId).ToListAsync()).ToHashSet();
        }
        return View("GuestCatalog", materials);
    }

 [AllowAnonymous,ResponseCache(Duration=0,Location=ResponseCacheLocation.None,NoStore=true)] public IActionResult Error()=>View(new ErrorViewModel{RequestId=Activity.Current?.Id??HttpContext.TraceIdentifier});
}
public static class SupplierScores
{
    public static IQueryable<PurchaseOrder> CompletedOrders(IQueryable<PurchaseOrder> orders) =>
        orders.Where(order => (order.Status == "Đã giao" || order.Status == "Giao trễ")
            && order.DeliveredDate.HasValue
            && order.ReceivedQuantity >= 0 && order.ReceivedQuantity <= order.Quantity
            && (order.ReceivedQuantity > 0 || order.AdditionalLines.Any(line => line.ReceivedQuantity > 0
                && line.ReceivedQuantity <= line.Quantity)));

    public static async Task<List<ScoreRow>> Get(AppDbContext db, string? group = null, DateTime? from = null, DateTime? to = null)
    {
        group = string.IsNullOrWhiteSpace(group) ? null : group.Trim();
        var query = db.PurchaseOrders.AsNoTracking();
        if (group != null)
            query = query.Where(order => order.Material!.Group == group || order.AdditionalLines.Any(line => line.Material!.Group == group));
        if (from.HasValue) query = query.Where(order => order.OrderDate >= from.Value.Date);
        var end = to.HasValue && to.Value.Date < DateTime.MaxValue.Date ? to.Value.Date.AddDays(1) : (DateTime?)null;
        if (end.HasValue) query = query.Where(order => order.OrderDate < end.Value);

        var orders = await query.Include(order => order.Supplier).Include(order => order.Material)
            .Include(order => order.AdditionalLines).ThenInclude(line => line.Material).ToListAsync();
        var completedQuery = CompletedOrders(query);
        var completedIds = (await completedQuery.Select(order => order.Id).ToListAsync()).ToHashSet();
        var completed = orders.Where(order => completedIds.Contains(order.Id)).ToLookup(order => order.SupplierId);
        var criteria = await db.EvaluationCriteria.Where(criterion => criterion.Active)
            .ToDictionaryAsync(criterion => criterion.Code, criterion => criterion.Weight);

        var inspectionQuery = db.QualityInspections.AsNoTracking().Where(inspection => inspection.QuantityReceived > 0
            && inspection.AcceptedQuantity >= 0 && inspection.AcceptedQuantity <= inspection.QuantityReceived);
        if (group != null) inspectionQuery = inspectionQuery.Where(inspection => inspection.Material!.Group == group);
        if (from.HasValue) inspectionQuery = inspectionQuery.Where(inspection => inspection.InspectedAt >= from.Value.Date);
        if (end.HasValue) inspectionQuery = inspectionQuery.Where(inspection => inspection.InspectedAt < end.Value);
        var inspections = await (
            from inspection in inspectionQuery
            join order in completedQuery on inspection.PurchaseOrderId equals order.Id
            select new { order.SupplierId, inspection.AcceptedQuantity, inspection.QuantityReceived, inspection.ServiceRating }
        ).ToListAsync();
        var inspectionLookup = inspections.ToLookup(inspection => inspection.SupplierId);

        bool InGroup(Material? material) => group == null || string.Equals(material?.Group, group, StringComparison.OrdinalIgnoreCase);

        var lines = completed.SelectMany(supplierOrders => supplierOrders).SelectMany(order =>
            (InGroup(order.Material)
                ? new[] { new ScoredLine(order.SupplierId, order.MaterialId, order.Quantity, order.ReceivedQuantity, order.UnitPrice) }
                : Array.Empty<ScoredLine>())
            .Concat(order.AdditionalLines.Where(line => InGroup(line.Material)).Select(line =>
                new ScoredLine(order.SupplierId, line.MaterialId, line.Quantity, line.ReceivedQuantity, line.UnitPrice))))
            .Where(line => line.Quantity > 0 && line.ReceivedQuantity >= 0 && line.ReceivedQuantity <= line.Quantity)
            .ToList();
        var linesBySupplier = lines.ToLookup(line => line.SupplierId);
        var lowestComparablePrice = lines.Where(line => line.UnitPrice > 0).GroupBy(line => line.MaterialId)
            .Where(materialLines => materialLines.Select(line => line.SupplierId).Distinct().Count() > 1)
            .ToDictionary(materialLines => materialLines.Key, materialLines => materialLines.Min(line => line.UnitPrice));

        var rows = new List<ScoreRow>();
        foreach (var supplierOrders in orders.GroupBy(order => order.SupplierId))
        {
            var supplier = supplierOrders.First().Supplier!;
            var eligibleOrders = completed[supplier.Id].ToList();
            if (eligibleOrders.Count == 0)
            {
                rows.Add(new ScoreRow(supplier, null, null, null, null, null, null, 0));
                continue;
            }

            var supplierLines = linesBySupplier[supplier.Id];
            var comparableLines = supplierLines.Where(line => line.UnitPrice > 0 && lowestComparablePrice.ContainsKey(line.MaterialId));
            var price = comparableLines.Average(line => (double?)(lowestComparablePrice[line.MaterialId] / line.UnitPrice * 100));
            var onTime = 100d * eligibleOrders.Count(order => order.DeliveredDate!.Value.Date <= order.ExpectedDate.Date) / eligibleOrders.Count;
            var ordered = supplierLines.Sum(line => line.Quantity);
            double? quantity = ordered > 0 ? (double)(supplierLines.Sum(line => line.ReceivedQuantity) / ordered * 100) : null;

            var supplierInspections = inspectionLookup[supplier.Id];
            var inspectedQuantity = supplierInspections.Sum(inspection => inspection.QuantityReceived);
            var qualityFlags = eligibleOrders.Where(order => (order.Quality == "Đạt yêu cầu" || order.Quality == "Không đạt")
                && InGroup(order.Material) && order.AdditionalLines.All(line => InGroup(line.Material))).ToList();
            double? quality = inspectedQuantity > 0
                ? (double)(supplierInspections.Sum(inspection => inspection.AcceptedQuantity) / inspectedQuantity * 100)
                : qualityFlags.Count > 0 ? 100d * qualityFlags.Count(order => order.Quality == "Đạt yêu cầu") / qualityFlags.Count : null;
            var service = supplierInspections.Average(inspection => (double?)inspection.ServiceRating);

            var parts = new (string Code, double? Score)[]
            {
                ("PRICE", price), ("ONTIME", onTime), ("QUANTITY", quantity), ("QUALITY", quality), ("SERVICE", service)
            };
            double totalWeight = 0, weightedScore = 0;
            foreach (var part in parts)
            {
                if (part.Score is not double score || !criteria.TryGetValue(part.Code, out var weight) || weight <= 0) continue;
                totalWeight += (double)weight;
                weightedScore += score * (double)weight;
            }

            rows.Add(new ScoreRow(supplier, totalWeight > 0 ? Round(weightedScore / totalWeight) : null,
                Round(price), Round(onTime), Round(quantity), Round(quality), Round(service), eligibleOrders.Count));
        }
        return rows.OrderByDescending(row => row.Total.HasValue).ThenByDescending(row => row.Total)
            .ThenBy(row => row.Supplier.Name).ToList();
    }

    private static double? Round(double? value) => value.HasValue ? Math.Round(value.Value, 1) : null;

    private record ScoredLine(int SupplierId, int MaterialId, decimal Quantity, decimal ReceivedQuantity, decimal UnitPrice);
}

public record ScoreRow(Supplier Supplier, double? Total, double? Price, double? OnTime, double? Quantity,
    double? Quality, double? Service, int Orders);

public record MaterialSpendRow(string Name, decimal Value);
