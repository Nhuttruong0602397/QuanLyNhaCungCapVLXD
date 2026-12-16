using Microsoft.EntityFrameworkCore;

namespace QuanLyNhaCungCapVLXD.Data;

public static class SupplierDocumentReminders
{
    public static Task RefreshAsync(AppDbContext db, int userId)
    {
        if (userId <= 0) return Task.CompletedTask;
        var today = DateTime.Today;
        return db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT dbo.SystemNotifications (NotificationKey, UserId, Title, Message, Severity, TargetUrl, CreatedAt)
            SELECT reminder.NotificationKey, {userId},
                CASE WHEN doc.ExpiresOn < {today} THEN N'Giấy tờ nhà cung cấp đã hết hạn'
                     ELSE N'Giấy tờ nhà cung cấp sắp hết hạn' END,
                CONCAT(supplier.Name, N' · ', doc.Title, N' · ', CONVERT(char(10), doc.ExpiresOn, 103)),
                CASE WHEN doc.ExpiresOn < {today} THEN N'Cao' ELSE N'Vừa' END,
                CONCAT('/Operations/SupplierDocuments/', supplier.Id), SYSDATETIME()
            FROM dbo.SupplierDocuments AS doc
            INNER JOIN dbo.Suppliers AS supplier ON supplier.Id = doc.SupplierId
            CROSS APPLY (VALUES (CONCAT(CASE WHEN doc.ExpiresOn < {today}
                THEN 'supplier-doc-expired-' ELSE 'supplier-doc-due-' END, doc.Id))) AS reminder(NotificationKey)
            WHERE doc.Archived = 0 AND doc.ExpiresOn <= {today.AddDays(30)}
              AND NOT EXISTS (
                SELECT 1 FROM dbo.SystemNotifications WITH (UPDLOCK, HOLDLOCK)
                WHERE NotificationKey = reminder.NotificationKey AND UserId = {userId}
              );
            """);
    }
}
