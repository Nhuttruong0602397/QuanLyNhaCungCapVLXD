using Microsoft.EntityFrameworkCore;
using QuanLyNhaCungCapVLXD.Models;

namespace QuanLyNhaCungCapVLXD.Data;

public class ConsultationAlert
{
    public int RequestId { get; init; }
    public required string Key { get; init; }
    public required string GuestName { get; init; }
    public required string MaterialName { get; init; }
    public DateTime CreatedAt { get; init; }
}

public static class ConsultationNotifications
{
    private const string Title = "Yêu cầu tư vấn vật liệu";

    public static Task PublishAsync(AppDbContext db, MaterialConsultation request, WorkHandover? handover = null)
    {
        var key = FormattableString.Invariant($"consultation-pending-{request.Id}-{handover?.Id ?? 0}");
        var target = FormattableString.Invariant($"/Work/Consultation/{request.Id}");
        var createdAt = handover?.TransferredAt ?? request.CreatedAt;
        return db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT dbo.SystemNotifications (NotificationKey, UserId, Title, Message, Severity, TargetUrl, CreatedAt)
            SELECT {key}, employee.Id, {Title}, CONCAT(guest.DisplayName, N' · ', {request.MaterialName}),
                N'Thông tin', {target}, {createdAt}
            FROM dbo.Users AS employee
            INNER JOIN dbo.Users AS guest ON guest.Id = {request.GuestId}
            WHERE employee.Role = N'Nhân viên' AND employee.IsActive = 1
                AND ({request.AssignedEmployeeId} IS NULL OR employee.Id = {request.AssignedEmployeeId})
                AND NOT EXISTS (
                    SELECT 1 FROM dbo.SystemNotifications WITH (UPDLOCK, HOLDLOCK)
                    WHERE NotificationKey = {key} AND UserId = employee.Id
                );
            """);
    }

    public static async Task RefreshAsync(AppDbContext db, int employeeId)
    {
        if (employeeId <= 0) return;

        var keys = db.SystemNotifications.Where(item => item.UserId == employeeId).Select(item => item.NotificationKey);
        var alerts = await db.ConsultationAlerts(employeeId).Where(alert => !keys.Contains(alert.Key)).ToListAsync();
        foreach (var alert in alerts)
        {
            var message = $"{alert.GuestName} · {alert.MaterialName}";
            var target = $"/Work/Consultation/{alert.RequestId}";
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT dbo.SystemNotifications (NotificationKey, UserId, Title, Message, Severity, TargetUrl, CreatedAt)
                SELECT {alert.Key}, {employeeId}, {Title}, {message}, N'Thông tin', {target}, {alert.CreatedAt}
                WHERE NOT EXISTS (
                    SELECT 1 FROM dbo.SystemNotifications WITH (UPDLOCK, HOLDLOCK)
                    WHERE NotificationKey = {alert.Key} AND UserId = {employeeId}
                );
                """);
        }
    }
}
