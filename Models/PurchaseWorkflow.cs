using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace QuanLyNhaCungCapVLXD.Models;

public class DeliveryScheduleChange
{
    public int Id { get; set; }
    public int PurchaseOrderId { get; set; }
    public PurchaseOrder? PurchaseOrder { get; set; }
    public DateTime PreviousDate { get; set; }
    public DateTime NewDate { get; set; }
    [MaxLength(500)] public string Reason { get; set; } = "";
    [MaxLength(100)] public string ChangedBy { get; set; } = "";
    public DateTime ChangedAt { get; set; } = DateTime.Now;
}

public class DeliveryBatch
{
    public int Id { get; set; }
    public int PurchaseOrderId { get; set; }
    public PurchaseOrder? PurchaseOrder { get; set; }
    public DateTime ReceivedDate { get; set; }
    [MaxLength(80)] public string DeliveryNoteNumber { get; set; } = "";
    public List<DeliveryLot> Lots { get; set; } = [];
}

public class DeliveryLot
{
    public int Id { get; set; }
    public int? AssignedEmployeeId { get; set; }
    public AppUser? AssignedEmployee { get; set; }
    public int DeliveryBatchId { get; set; }
    public DeliveryBatch? DeliveryBatch { get; set; }
    public int? PurchaseOrderLineId { get; set; }
    public PurchaseOrderLine? PurchaseOrderLine { get; set; }
    public int MaterialId { get; set; }
    public Material? Material { get; set; }
    [Precision(18, 2)] public decimal Quantity { get; set; }
    [MaxLength(100)] public string LotCode { get; set; } = "";
    public DateTime? ManufacturedDate { get; set; }
    [MaxLength(150)] public string CertificateNumber { get; set; } = "";
    public int? CertificateId { get; set; }
    public WorkflowAttachment? Certificate { get; set; }
}

public class PurchaseInvoice
{
    public int Id { get; set; }
    public int PurchaseOrderId { get; set; }
    public PurchaseOrder? PurchaseOrder { get; set; }
    [MaxLength(80)] public string Number { get; set; } = "";
    public DateTime IssuedDate { get; set; }
    public List<PurchaseInvoiceLine> Lines { get; set; } = [];
}

public class PurchaseInvoiceLine
{
    public int Id { get; set; }
    public int PurchaseInvoiceId { get; set; }
    public PurchaseInvoice? PurchaseInvoice { get; set; }
    public int? PurchaseOrderLineId { get; set; }
    public PurchaseOrderLine? PurchaseOrderLine { get; set; }
    [Precision(18, 2)] public decimal Quantity { get; set; }
}

public class MaterialReturn
{
    public int Id { get; set; }
    public int QualityInspectionId { get; set; }
    public QualityInspection? QualityInspection { get; set; }
    [Precision(18, 2)] public decimal Quantity { get; set; }
    [MaxLength(500)] public string Reason { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime? SupplierReceivedDate { get; set; }
    public DateTime? ReplacementDate { get; set; }
    [MaxLength(500)] public string? ReceivedNote { get; set; }
    [MaxLength(500)] public string? ReplacementNote { get; set; }
}

public class WorkflowAttachment
{
    public int Id { get; set; }
    [MaxLength(255)] public string FileName { get; set; } = "";
    [MaxLength(40)] public string ContentType { get; set; } = "";
    public byte[] Content { get; set; } = [];
}

public class SupplierDocument
{
    public int Id { get; set; }
    public int SupplierId { get; set; }
    public Supplier? Supplier { get; set; }
    [MaxLength(40)] public string Category { get; set; } = "";
    [MaxLength(150)] public string Title { get; set; } = "";
    [MaxLength(100)] public string Number { get; set; } = "";
    public DateTime? ExpiresOn { get; set; }
    public int AttachmentId { get; set; }
    public WorkflowAttachment? Attachment { get; set; }
    public bool Archived { get; set; }
}
