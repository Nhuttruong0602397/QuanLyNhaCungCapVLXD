using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QuanLyNhaCungCapVLXD.Data;
using QuanLyNhaCungCapVLXD.Models;

namespace QuanLyNhaCungCapVLXD.Controllers;

[Authorize(Roles = "Khách"), AutoValidateAntiforgeryToken]
public class ConsultationController(AppDbContext db) : Controller
{
    private int GuestId => int.Parse(User.FindFirstValue("UserId")!);

    public async Task<IActionResult> Index() => View(await db.MaterialConsultations.AsNoTracking()
        .Where(request => request.GuestId == GuestId)
        .OrderByDescending(request => request.CreatedAt).ThenByDescending(request => request.Id).ToListAsync());

    public async Task<IActionResult> Saved()
    {
        var materials = await db.SavedMaterials.AsNoTracking().Where(item => item.GuestId == GuestId)
            .Select(item => item.Material!).OrderBy(material => material.Name).ToListAsync();
        ViewBag.CatalogSection = "materials";
        ViewBag.SavedPage = true;
        ViewBag.SavedMaterialIds = materials.Select(material => material.Id).ToHashSet();
        return View("~/Views/Home/GuestCatalog.cshtml", materials);
    }

    [HttpPost]
    public async Task<IActionResult> SaveMaterial(int id, bool save, bool fromSaved)
    {
        if (!ModelState.IsValid || !await db.Materials.AnyAsync(material => material.Id == id)) return NotFound();
        var guestId = GuestId;
        if (save)
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO dbo.SavedMaterials (GuestId, MaterialId)
                SELECT {guestId}, {id}
                WHERE NOT EXISTS (
                    SELECT 1 FROM dbo.SavedMaterials WITH (UPDLOCK, HOLDLOCK)
                    WHERE GuestId = {guestId} AND MaterialId = {id}
                );
                """);
        }
        else
        {
            await db.SavedMaterials.Where(item => item.GuestId == guestId && item.MaterialId == id).ExecuteDeleteAsync();
        }

        return fromSaved ? RedirectToAction(nameof(Saved))
            : RedirectToAction("Catalog", "Home", new { section = "materials" });
    }

    [HttpGet]
    public async Task<IActionResult> Create(int id)
    {
        var material = await db.Materials.FindAsync(id);
        return material == null ? NotFound() : View(material);
    }

    [HttpPost]
    public async Task<IActionResult> Create(int id, string? quantity, string? question)
    {
        var material = await db.Materials.FindAsync(id);
        if (material == null) return NotFound();
        question = question?.Trim();
        if (!ModelState.IsValid
            || !decimal.TryParse(quantity, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount)
            || amount is <= 0 or > 9999999999999999.99m || decimal.Round(amount, 2) != amount
            || string.IsNullOrEmpty(question) || question.Length > 1500)
        {
            ModelState.AddModelError("", "Nhập số lượng dương tối đa hai chữ số thập phân và câu hỏi dài tối đa 1.500 ký tự.");
            ViewBag.Quantity = quantity;
            ViewBag.Question = question;
            return View(material);
        }

        await using var transaction = await db.Database.BeginTransactionAsync();
        var request = new MaterialConsultation
        {
            GuestId = GuestId, MaterialId = id, MaterialName = material.Name, Unit = material.Unit,
            Quantity = amount, Question = question
        };
        db.MaterialConsultations.Add(request);
        await db.SaveChangesAsync();
        await ConsultationNotifications.PublishAsync(db, request);
        await transaction.CommitAsync();
        TempData["Success"] = "Đã gửi yêu cầu tư vấn.";
        return RedirectToAction(nameof(Index));
    }
}
