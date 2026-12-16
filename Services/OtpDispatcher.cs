using Microsoft.EntityFrameworkCore;
using QuanLyNhaCungCapVLXD.Data;

namespace QuanLyNhaCungCapVLXD.Services;

public sealed class OtpDispatcher(IServiceScopeFactory scopes, ILogger<OtpDispatcher> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        var cleanupAfter = DateTime.MinValue;
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var scope = scopes.CreateScope();
                var transport = scope.ServiceProvider.GetRequiredService<OtpTransport>();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var now = DateTime.UtcNow;
                if (cleanupAfter < now)
                {
                    await db.AccountOtpChallenges.Where(item => item.CreatedAt < now.AddDays(-1))
                        .ExecuteDeleteAsync(stoppingToken);
                    cleanupAfter = now.AddHours(1);
                }
                if (transport.Availability is { Email: false, Sms: false }) continue;
                await DispatchAsync(scope.ServiceProvider, db, transport, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception error)
            {
                log.LogWarning("OTP dispatcher could not complete its turn ({ErrorType}).", error.GetType().Name);
            }
        }
    }

    private async Task DispatchAsync(IServiceProvider services, AppDbContext db, OtpTransport transport,
        CancellationToken stoppingToken)
    {
        var now = DateTime.UtcNow;
        var pending = db.AccountOtpChallenges.Where(item => item.DispatchStartedAt == null && item.UsedAt == null
            && item.EncryptedCode != null && item.ExpiresAt > now);
        var item = await pending.AsNoTracking().OrderBy(x => x.CreatedAt).FirstOrDefaultAsync(stoppingToken);
        if (item == null) return;
        var claimed = await pending.Where(x => x.Id == item.Id).ExecuteUpdateAsync(
            update => update.SetProperty(x => x.DispatchStartedAt, now), stoppingToken);
        if (claimed == 0) return;

        var query = db.AccountOtpChallenges.Where(candidate => candidate.Id == item.Id);
        try
        {
            var otp = services.GetRequiredService<AccountOtpService>();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(15));
            await transport.SendAsync(item.Channel, item.Destination, otp.Decrypt(item), timeout.Token);
            await query.ExecuteUpdateAsync(update => update.SetProperty(x => x.SentAt, DateTime.UtcNow), stoppingToken);
        }
        catch (Exception error) when (!stoppingToken.IsCancellationRequested)
        {
            await query.ExecuteUpdateAsync(update => update.SetProperty(x => x.EncryptedCode, (string?)null)
                .SetProperty(x => x.PendingPasswordHash, (string?)null), stoppingToken);
            log.LogWarning("OTP delivery via {Channel} failed ({ErrorType}).", item.Channel, error.GetType().Name);
        }
    }
}
