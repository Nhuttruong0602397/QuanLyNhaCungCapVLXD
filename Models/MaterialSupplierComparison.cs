namespace QuanLyNhaCungCapVLXD.Models;

public record MaterialSupplierComparison(
    IReadOnlyList<Material> Materials,
    IReadOnlyList<Supplier> Suppliers,
    Material? SelectedMaterial,
    IReadOnlyList<int?> SelectedSupplierIds,
    IReadOnlyList<MaterialSupplierComparisonRow> Rows);

public record MaterialSupplierComparisonRow(
    string SupplierName,
    decimal? UnitPrice,
    string? OrderCode,
    DateTime? OrderDate,
    decimal? AcceptedQuantity,
    decimal? InspectedQuantity,
    int InspectionCount)
{
    public decimal? AcceptanceRate => InspectedQuantity > 0
        ? Math.Round(AcceptedQuantity!.Value / InspectedQuantity.Value * 100, 2)
        : null;
}
