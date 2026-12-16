using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using QuanLyNhaCungCapVLXD.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using QuanLyNhaCungCapVLXD.Controllers;
using QuanLyNhaCungCapVLXD.Models;
using QuanLyNhaCungCapVLXD.Data;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllersWithViews();
builder.Services.AddDbContext<AppDbContext>(o => o.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));
builder.Services.AddAuthentication("Cookies").AddCookie("Cookies", options =>
{
    options.LoginPath = "/Account/Login";
    options.AccessDeniedPath = "/Account/Login";
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.Events.OnValidatePrincipal = async context =>
    {
        var principal = context.Principal;
        if (int.TryParse(principal?.FindFirst("UserId")?.Value, out var id))
        {
            var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
            var account = await db.Users.Where(user => user.Id == id && user.IsActive)
                .Select(user => new { user.PasswordHash, user.Role }).SingleOrDefaultAsync();
            var version = principal?.FindFirst(AccountController.PasswordVersionClaim)?.Value;
            var role = principal?.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value;
            if (account != null && account.Role == role && version == AccountController.PasswordVersion(account.PasswordHash)) return;
        }
        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync("Cookies");
    };
});
builder.Services.AddAuthorization();
builder.Services.AddDataProtection();
builder.Services.AddScoped<AccountOtpService>();
builder.Services.AddScoped<OtpTransport>();
builder.Services.AddHostedService<OtpDispatcher>();
builder.Services.AddHttpClient("otp-sms").ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("otp-send", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions
        { PermitLimit = 12, Window = TimeSpan.FromMinutes(10), QueueLimit = 0 }));
});
builder.Services.AddScoped<IPasswordHasher<AppUser>, PasswordHasher<AppUser>>();
var app = builder.Build();
if (!app.Environment.IsDevelopment()) { app.UseExceptionHandler("/Home/Error"); app.UseHsts(); }
app.UseHttpsRedirection();
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/uploads/contracts"))
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        return;
    }
    await next(context);
});
app.UseStaticFiles(); app.UseRouting(); app.UseRateLimiter(); app.UseAuthentication(); app.UseAuthorization();
using (var scope = app.Services.CreateScope()) { var db = scope.ServiceProvider.GetRequiredService<AppDbContext>(); var hasher=scope.ServiceProvider.GetRequiredService<IPasswordHasher<AppUser>>(); await db.Database.MigrateAsync(); await FeatureSampleData.InitializeAsync(db, hasher); await FeatureSampleData.AddCatalogComparisonsAsync(db); await LegacyTextRepair.RepairDatabaseAsync(db); }
app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");
app.Run();
