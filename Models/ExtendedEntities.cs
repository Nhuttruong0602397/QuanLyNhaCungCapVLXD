using System.ComponentModel.DataAnnotations;

namespace QuanLyNhaCungCapVLXD.Models;

public class QualityInspection
{
    public int Id { get; set; }
    [Required, StringLength(24)] public string Code { get; set; } = "";
    public int PurchaseOrderId { get; set; }
    public PurchaseOrder? PurchaseOrder { get; set; }
    public int? DeliveryLotId { get; set; }
    public DeliveryLot? DeliveryLot { get; set; }
    public int? PurchaseOrderLineId { get; set; }
    public PurchaseOrderLine? PurchaseOrderLine { get; set; }
    public int MaterialId { get; set; }
    public Material? Material { get; set; }
    [Range(0.01, double.MaxValue)] public decimal QuantityReceived { get; set; }
    [Range(0, double.MaxValue)] public decimal AcceptedQuantity { get; set; }
    [Range(0, double.MaxValue)] public decimal RejectedQuantity { get; set; }
    [Required, StringLength(30)] public string Outcome { get; set; } = "Đạt";
    [StringLength(1000)] public string DefectDescription { get; set; } = "";
    [StringLength(300)] public string? ImagePath { get; set; }
    public DateTime InspectedAt { get; set; } = DateTime.Now;
    public int InspectorId { get; set; }
    public AppUser? Inspector { get; set; }
    [Range(0, 100)] public int? ServiceRating { get; set; }
}

public class SupplierContract
{
    public int Id { get; set; }
    [Required, StringLength(40)] public string Code { get; set; } = "";
    [Required, StringLength(180)] public string Name { get; set; } = "";
    public int SupplierId { get; set; }
    public Supplier? Supplier { get; set; }
    public DateTime SignedDate { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    [Range(0, double.MaxValue)] public decimal Value { get; set; }
    [StringLength(500)] public string PaymentTerms { get; set; } = "";
    [StringLength(300)] public string? FilePath { get; set; }
    [StringLength(180)] public string? OriginalFileName { get; set; }
    [StringLength(24)] public string Status { get; set; } = "Đang hiệu lực";
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
    public ICollection<ContractChangeLog> Changes { get; set; } = new List<ContractChangeLog>();
}

public class ContractChangeLog
{
    public int Id { get; set; }
    public int ContractId { get; set; }
    public SupplierContract? Contract { get; set; }
    [StringLength(40)] public string Action { get; set; } = "Cập nhật";
    [StringLength(1000)] public string Details { get; set; } = "";
    [StringLength(100)] public string ChangedBy { get; set; } = "";
    public DateTime ChangedAt { get; set; } = DateTime.Now;
}

public class PurchaseRequest
{
    public int Id { get; set; }
    [Required, StringLength(30)] public string Code { get; set; } = "";
    [Required, StringLength(150)] public string MaterialName { get; set; } = "";
    public int? MaterialId { get; set; }
    public Material? Material { get; set; }
    [Required, StringLength(80)] public string MaterialGroup { get; set; } = "";
    [Required, StringLength(30)] public string Unit { get; set; } = "";
    [Range(0.01, double.MaxValue)] public decimal Quantity { get; set; }
    [StringLength(500)] public string Reason { get; set; } = "";
    public int? SuggestedSupplierId { get; set; }
    public Supplier? SuggestedSupplier { get; set; }
    [Range(0, double.MaxValue)] public decimal? EstimatedUnitPrice { get; set; }
    [Required, StringLength(24)] public string Status { get; set; } = "Chờ phê duyệt";
    public int RequestedById { get; set; }
    public AppUser? RequestedBy { get; set; }
    public DateTime RequestedAt { get; set; } = DateTime.Now;
    public int? ReviewedById { get; set; }
    public AppUser? ReviewedBy { get; set; }
    public DateTime? ReviewedAt { get; set; }
    [StringLength(500)] public string? RejectionReason { get; set; }
    public int? PurchaseOrderId { get; set; }
}

public class EvaluationCriterion
{
    public int Id { get; set; }
    [Required, StringLength(32)] public string Code { get; set; } = "";
    [Required, StringLength(100)] public string Name { get; set; } = "";
    [Range(0, 100)] public decimal Weight { get; set; }
    [StringLength(300)] public string Description { get; set; } = "";
    public bool Active { get; set; } = true;
}

public class SupplierEvaluationSnapshot
{
    public int Id { get; set; }
    public int SupplierId { get; set; }
    public Supplier? Supplier { get; set; }
    [StringLength(80)] public string MaterialGroup { get; set; } = "";
    public DateTime PeriodStart { get; set; }
    public DateTime PeriodEnd { get; set; }
    public decimal TotalScore { get; set; }
    [StringLength(2000)] public string CriteriaJson { get; set; } = "{}";
    [StringLength(100)] public string SavedBy { get; set; } = "";
    public DateTime SavedAt { get; set; } = DateTime.Now;
}

public class SystemNotification
{
    public int Id { get; set; }
    [Required, StringLength(180)] public string NotificationKey { get; set; } = "";
    public int? UserId { get; set; }
    public AppUser? User { get; set; }
    [Required, StringLength(180)] public string Title { get; set; } = "";
    [StringLength(700)] public string Message { get; set; } = "";
    [StringLength(20)] public string Severity { get; set; } = "Thông tin";
    [StringLength(300)] public string? TargetUrl { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime? ReadAt { get; set; }
}

public class UserActivityLog
{
    public int Id { get; set; }
    public int? SubjectUserId { get; set; }
    public AppUser? SubjectUser { get; set; }
    [Required, StringLength(40)] public string Action { get; set; } = "";
    [StringLength(500)] public string Details { get; set; } = "";
    [StringLength(100)] public string Actor { get; set; } = "";
    public DateTime OccurredAt { get; set; } = DateTime.Now;
}
