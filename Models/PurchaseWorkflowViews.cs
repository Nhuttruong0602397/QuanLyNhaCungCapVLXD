namespace QuanLyNhaCungCapVLXD.Models;

public record OrderProgressLine(int Key, string Name, string Unit, decimal Ordered, decimal Received, decimal Invoiced)
{
    public decimal Remaining => Math.Max(0, Ordered - Received);
}

public record OrderTrackingView(PurchaseOrder Order, List<OrderProgressLine> Lines, List<DeliveryScheduleChange> Schedule,
    List<DeliveryBatch> Batches, List<PurchaseInvoice> Invoices, List<QualityInspection> Inspections, List<MaterialReturn> Returns)
{
    public bool CanReceive => Order.Status != "Đã hủy" && Lines.Any(line => line.Remaining > 0);
}

public class DeliveryLotInput
{
    public int LineKey { get; set; }
    public decimal? Quantity { get; set; }
    public string? LotCode { get; set; }
    public DateTime? ManufacturedDate { get; set; }
    public string? CertificateNumber { get; set; }
    public IFormFile? CertificateFile { get; set; }
}

public record SupplierDocumentRow(int Id, string Category, string Title, string Number, DateTime? ExpiresOn,
    bool Archived, int AttachmentId, string FileName);

public record SupplierDocumentsView(Supplier Supplier, List<SupplierDocumentRow> Documents);

public record LotInspectionView(DeliveryLot Lot, decimal Remaining);
