using Microsoft.EntityFrameworkCore;
using QuanLyNhaCungCapVLXD.Models;
namespace QuanLyNhaCungCapVLXD.Data;
public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options) {
 public DbSet<Supplier> Suppliers => Set<Supplier>(); public DbSet<Material> Materials => Set<Material>(); public DbSet<MaterialGroup> MaterialGroups => Set<MaterialGroup>(); public DbSet<PurchaseOrderLine> PurchaseOrderLines => Set<PurchaseOrderLine>(); public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>(); public DbSet<AppUser> Users => Set<AppUser>(); public DbSet<QualityInspection> QualityInspections => Set<QualityInspection>(); public DbSet<SupplierContract> SupplierContracts => Set<SupplierContract>(); public DbSet<ContractChangeLog> ContractChangeLogs => Set<ContractChangeLog>(); public DbSet<PurchaseRequest> PurchaseRequests => Set<PurchaseRequest>(); public DbSet<EvaluationCriterion> EvaluationCriteria => Set<EvaluationCriterion>(); public DbSet<SupplierEvaluationSnapshot> SupplierEvaluationSnapshots => Set<SupplierEvaluationSnapshot>(); public DbSet<SystemNotification> SystemNotifications => Set<SystemNotification>(); public DbSet<UserActivityLog> UserActivityLogs => Set<UserActivityLog>();
    public DbSet<AccountOtpChallenge> AccountOtpChallenges => Set<AccountOtpChallenge>();
    public DbSet<DeliveryScheduleChange> DeliveryScheduleChanges => Set<DeliveryScheduleChange>();
    public DbSet<DeliveryBatch> DeliveryBatches => Set<DeliveryBatch>();
    public DbSet<DeliveryLot> DeliveryLots => Set<DeliveryLot>();
    public DbSet<PurchaseInvoice> PurchaseInvoices => Set<PurchaseInvoice>();
    public DbSet<MaterialReturn> MaterialReturns => Set<MaterialReturn>();
    public DbSet<SupplierDocument> SupplierDocuments => Set<SupplierDocument>();
    public DbSet<WorkflowAttachment> WorkflowAttachments => Set<WorkflowAttachment>();

    public DbSet<MaterialConsultation> MaterialConsultations => Set<MaterialConsultation>();
    public DbSet<SavedMaterial> SavedMaterials => Set<SavedMaterial>();
    public DbSet<WorkHandover> WorkHandovers => Set<WorkHandover>();

    public IQueryable<AppUser> ActiveEmployees => Users.Where(user => user.IsActive && user.Role == "Nhân viên");

    public async Task<bool> CanHandleAsync(int? assignedEmployeeId, int employeeId) =>
        !assignedEmployeeId.HasValue || assignedEmployeeId == employeeId
        || !await ActiveEmployees.AnyAsync(user => user.Id == assignedEmployeeId.Value);

    private static void ConfigureCustomerWork(ModelBuilder builder)
    {
        var request = builder.Entity<MaterialConsultation>();
        request.HasIndex(item => new { item.GuestId, item.CreatedAt });
        request.HasOne(item => item.Guest).WithMany().OnDelete(DeleteBehavior.Restrict);
        request.HasOne<Material>().WithMany().HasForeignKey(item => item.MaterialId).OnDelete(DeleteBehavior.SetNull);
        request.HasOne(item => item.AssignedEmployee).WithMany().OnDelete(DeleteBehavior.Restrict);
        request.HasOne(item => item.RespondedBy).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.Entity<DeliveryLot>().HasOne(item => item.AssignedEmployee).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.Entity<SavedMaterial>().HasKey(item => new { item.GuestId, item.MaterialId });

        var history = builder.Entity<WorkHandover>();
        history.ToTable(table => table.HasCheckConstraint("CK_WorkHandovers_Target",
            "([MaterialConsultationId] IS NULL AND [DeliveryLotId] IS NOT NULL) OR ([MaterialConsultationId] IS NOT NULL AND [DeliveryLotId] IS NULL)"));
        history.HasOne<MaterialConsultation>().WithMany().HasForeignKey(item => item.MaterialConsultationId).OnDelete(DeleteBehavior.Restrict);
        history.HasOne<DeliveryLot>().WithMany().HasForeignKey(item => item.DeliveryLotId).OnDelete(DeleteBehavior.Restrict);
        history.HasOne(item => item.FromEmployee).WithMany().OnDelete(DeleteBehavior.Restrict);
        history.HasOne(item => item.ToEmployee).WithMany().OnDelete(DeleteBehavior.Restrict);
    }

    public IQueryable<MaterialConsultation> PendingConsultationsForEmployee(int employeeId) =>
        MaterialConsultations.Where(request => request.RespondedAt == null
            && (request.AssignedEmployeeId == null || request.AssignedEmployeeId == employeeId
                || !ActiveEmployees.Any(employee => employee.Id == request.AssignedEmployeeId)));

    public IQueryable<ConsultationAlert> ConsultationAlerts(int employeeId) =>
        from request in PendingConsultationsForEmployee(employeeId)
        let handover = WorkHandovers.Where(item => item.MaterialConsultationId == request.Id)
            .OrderByDescending(item => item.Id).FirstOrDefault()
        select new ConsultationAlert
        {
            RequestId = request.Id,
            Key = "consultation-pending-" + request.Id.ToString() + "-" + (handover == null ? 0 : handover.Id).ToString(),
            GuestName = request.Guest!.DisplayName,
            MaterialName = request.MaterialName,
            CreatedAt = handover == null ? request.CreatedAt : handover.TransferredAt
        };

    public IQueryable<SystemNotification> VisibleNotifications(int userId, bool isAdmin)
    {
        var notifications = SystemNotifications.Where(notification => notification.UserId == userId);
        if (isAdmin)
            return notifications.Where(notification => !notification.NotificationKey.StartsWith("consultation-pending-"));

        return notifications.Where(notification =>
            !notification.NotificationKey.StartsWith("contract-")
            && (notification.TargetUrl == null || !notification.TargetUrl.StartsWith("/Features/Contract"))
            && (!notification.NotificationKey.StartsWith("consultation-pending-")
                || ConsultationAlerts(userId).Any(alert => alert.Key == notification.NotificationKey)));
    }

    public Task<PurchaseOrder?> LockOrderAsync(int id) => PurchaseOrders
        .FromSqlInterpolated($"SELECT * FROM dbo.PurchaseOrders WITH (UPDLOCK, HOLDLOCK) WHERE Id = {id}")
        .Include(order => order.AdditionalLines).SingleOrDefaultAsync();

    public async Task<bool> HasDetailedOrderRecordsAsync(int id) =>
        await DeliveryBatches.AnyAsync(batch => batch.PurchaseOrderId == id)
        || await PurchaseInvoices.AnyAsync(invoice => invoice.PurchaseOrderId == id)
        || await QualityInspections.AnyAsync(inspection => inspection.PurchaseOrderId == id);

    private static void ConfigurePurchaseWorkflow(ModelBuilder builder)
    {
        builder.Entity<AppUser>().HasIndex(user => user.VerifiedEmail).IsUnique();
        builder.Entity<AppUser>().HasIndex(user => user.VerifiedPhone).IsUnique();
        builder.Entity<AccountOtpChallenge>().HasIndex(item => new { item.Username, item.CreatedAt });
        builder.Entity<AccountOtpChallenge>().HasIndex(item => new { item.Destination, item.CreatedAt });
        builder.Entity<AccountOtpChallenge>().HasIndex(item => new { item.DispatchStartedAt, item.CreatedAt });
        builder.Entity<DeliveryScheduleChange>().HasOne(x => x.PurchaseOrder).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.Entity<DeliveryBatch>().HasOne(x => x.PurchaseOrder).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.Entity<DeliveryBatch>().HasIndex(x => new { x.PurchaseOrderId, x.DeliveryNoteNumber }).IsUnique();
        builder.Entity<DeliveryLot>().HasOne(x => x.PurchaseOrderLine).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.Entity<DeliveryLot>().HasOne(x => x.Material).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.Entity<DeliveryLot>().HasOne(x => x.Certificate).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.Entity<QualityInspection>().HasOne(x => x.DeliveryLot).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.Entity<PurchaseInvoice>().HasOne(x => x.PurchaseOrder).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.Entity<PurchaseInvoice>().HasIndex(x => new { x.PurchaseOrderId, x.Number }).IsUnique();
        builder.Entity<PurchaseInvoiceLine>().HasOne(x => x.PurchaseOrderLine).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.Entity<MaterialReturn>().HasOne(x => x.QualityInspection).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.Entity<SupplierDocument>().HasOne(x => x.Supplier).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.Entity<SupplierDocument>().HasOne(x => x.Attachment).WithMany().OnDelete(DeleteBehavior.Restrict);
    }
 protected override void OnModelCreating(ModelBuilder b) { ConfigurePurchaseWorkflow(b); ConfigureCustomerWork(b); b.Entity<Supplier>().HasIndex(x=>x.Code).IsUnique(); b.Entity<AppUser>().HasIndex(x=>x.Username).IsUnique(); b.Entity<AppUser>().Property(x=>x.IsActive).HasDefaultValue(true); b.Entity<MaterialGroup>().HasIndex(x=>x.Name).IsUnique(); b.Entity<PurchaseOrder>().HasIndex(x=>x.Code).IsUnique(); b.Entity<PurchaseOrder>().HasOne(x=>x.Supplier).WithMany(x=>x.Orders).HasForeignKey(x=>x.SupplierId).OnDelete(DeleteBehavior.Restrict); b.Entity<PurchaseOrder>().HasOne(x=>x.Material).WithMany().HasForeignKey(x=>x.MaterialId).OnDelete(DeleteBehavior.Restrict); b.Entity<PurchaseOrder>().Ignore(x=>x.Total); b.Entity<QualityInspection>().HasIndex(x=>x.Code).IsUnique(); b.Entity<SupplierContract>().HasIndex(x=>x.Code).IsUnique(); b.Entity<PurchaseRequest>().HasIndex(x=>x.Code).IsUnique(); b.Entity<EvaluationCriterion>().HasIndex(x=>x.Code).IsUnique(); b.Entity<SystemNotification>().HasIndex(x=>new{x.NotificationKey,x.UserId}).IsUnique(); b.Entity<QualityInspection>().HasOne(x=>x.PurchaseOrder).WithMany().HasForeignKey(x=>x.PurchaseOrderId).OnDelete(DeleteBehavior.Restrict); b.Entity<QualityInspection>().HasOne(x=>x.PurchaseOrderLine).WithMany().HasForeignKey(x=>x.PurchaseOrderLineId).OnDelete(DeleteBehavior.Restrict); b.Entity<QualityInspection>().HasOne(x=>x.Material).WithMany().HasForeignKey(x=>x.MaterialId).OnDelete(DeleteBehavior.Restrict); b.Entity<QualityInspection>().HasOne(x=>x.Inspector).WithMany().HasForeignKey(x=>x.InspectorId).OnDelete(DeleteBehavior.Restrict); b.Entity<SupplierContract>().HasOne(x=>x.Supplier).WithMany().HasForeignKey(x=>x.SupplierId).OnDelete(DeleteBehavior.Restrict); b.Entity<ContractChangeLog>().HasOne(x=>x.Contract).WithMany(x=>x.Changes).HasForeignKey(x=>x.ContractId).OnDelete(DeleteBehavior.Cascade); b.Entity<PurchaseRequest>().HasOne(x=>x.Material).WithMany().HasForeignKey(x=>x.MaterialId).OnDelete(DeleteBehavior.Restrict); b.Entity<PurchaseRequest>().HasOne(x=>x.SuggestedSupplier).WithMany().HasForeignKey(x=>x.SuggestedSupplierId).OnDelete(DeleteBehavior.Restrict); b.Entity<PurchaseRequest>().HasOne(x=>x.RequestedBy).WithMany().HasForeignKey(x=>x.RequestedById).OnDelete(DeleteBehavior.Restrict); b.Entity<PurchaseRequest>().HasOne(x=>x.ReviewedBy).WithMany().HasForeignKey(x=>x.ReviewedById).OnDelete(DeleteBehavior.Restrict); b.Entity<SupplierEvaluationSnapshot>().HasOne(x=>x.Supplier).WithMany().HasForeignKey(x=>x.SupplierId).OnDelete(DeleteBehavior.Restrict); b.Entity<SystemNotification>().HasOne(x=>x.User).WithMany().HasForeignKey(x=>x.UserId).OnDelete(DeleteBehavior.Cascade); b.Entity<UserActivityLog>().HasOne(x=>x.SubjectUser).WithMany().HasForeignKey(x=>x.SubjectUserId).OnDelete(DeleteBehavior.SetNull); b.Entity<PurchaseOrderLine>().HasOne(x=>x.PurchaseOrder).WithMany(x=>x.AdditionalLines).HasForeignKey(x=>x.PurchaseOrderId).OnDelete(DeleteBehavior.Cascade); b.Entity<PurchaseOrderLine>().HasOne(x=>x.Material).WithMany().HasForeignKey(x=>x.MaterialId).OnDelete(DeleteBehavior.Restrict); b.Entity<PurchaseOrderLine>().Property(x=>x.Quantity).HasPrecision(18,2); b.Entity<PurchaseOrderLine>().Property(x=>x.ReceivedQuantity).HasPrecision(18,2); b.Entity<PurchaseOrderLine>().Property(x=>x.UnitPrice).HasPrecision(18,2); b.Entity<QualityInspection>().Property(x=>x.QuantityReceived).HasPrecision(18,2); b.Entity<QualityInspection>().Property(x=>x.AcceptedQuantity).HasPrecision(18,2); b.Entity<QualityInspection>().Property(x=>x.RejectedQuantity).HasPrecision(18,2); b.Entity<SupplierContract>().Property(x=>x.Value).HasPrecision(18,2); b.Entity<PurchaseRequest>().Property(x=>x.Quantity).HasPrecision(18,2); b.Entity<PurchaseRequest>().Property(x=>x.EstimatedUnitPrice).HasPrecision(18,2); b.Entity<EvaluationCriterion>().Property(x=>x.Weight).HasPrecision(5,2); b.Entity<SupplierEvaluationSnapshot>().Property(x=>x.TotalScore).HasPrecision(5,2); b.Entity<Material>().Property(x=>x.ReferencePrice).HasPrecision(18,2); b.Entity<PurchaseOrder>().Property(x=>x.UnitPrice).HasPrecision(18,2); b.Entity<PurchaseOrder>().Property(x=>x.Quantity).HasPrecision(18,2); b.Entity<PurchaseOrder>().Property(x=>x.ReceivedQuantity).HasPrecision(18,2); }
}
