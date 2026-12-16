using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace QuanLyNhaCungCapVLXD.Models;

public class MaterialConsultation
{
    public int Id { get; set; }
    public int GuestId { get; set; }
    public AppUser? Guest { get; set; }
    public int? MaterialId { get; set; }
    [MaxLength(150)] public string MaterialName { get; set; } = "";
    [MaxLength(30)] public string Unit { get; set; } = "";
    [Precision(18, 2)] public decimal Quantity { get; set; }
    [MaxLength(1500)] public string Question { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public int? AssignedEmployeeId { get; set; }
    public AppUser? AssignedEmployee { get; set; }
    public int? RespondedById { get; set; }
    public AppUser? RespondedBy { get; set; }
    [MaxLength(2000)] public string? Reply { get; set; }
    public DateTime? RespondedAt { get; set; }
}

public class SavedMaterial
{
    public int GuestId { get; set; }
    public AppUser? Guest { get; set; }
    public int MaterialId { get; set; }
    public Material? Material { get; set; }
}

public class WorkHandover
{
    public int Id { get; set; }
    public int? MaterialConsultationId { get; set; }
    public int? DeliveryLotId { get; set; }
    public int FromEmployeeId { get; set; }
    public AppUser? FromEmployee { get; set; }
    public int ToEmployeeId { get; set; }
    public AppUser? ToEmployee { get; set; }
    [MaxLength(500)] public string Reason { get; set; } = "";
    public DateTime TransferredAt { get; set; } = DateTime.Now;
}
