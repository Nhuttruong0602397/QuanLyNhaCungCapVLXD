using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using QuanLyNhaCungCapVLXD.Models;
using QuanLyNhaCungCapVLXD.Data;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllersWithViews();
builder.Services.AddDbContext<AppDbContext>(o => o.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));
builder.Services.AddAuthentication("Cookies").AddCookie("Cookies", o => { o.LoginPath = "/Account/Login"; o.AccessDeniedPath = "/Account/Login"; o.ExpireTimeSpan = TimeSpan.FromHours(8); o.Events.OnValidatePrincipal = async context => { var idText = context.Principal?.FindFirst("UserId")?.Value; if (int.TryParse(idText, out var id)) { var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>(); if (!await db.Users.AnyAsync(u => u.Id == id && u.IsActive)) { context.RejectPrincipal(); await context.HttpContext.SignOutAsync("Cookies"); } } }; });
builder.Services.AddAuthorization();
builder.Services.AddScoped<IPasswordHasher<AppUser>, PasswordHasher<AppUser>>();
var app = builder.Build();
if (!app.Environment.IsDevelopment()) { app.UseExceptionHandler("/Home/Error"); app.UseHsts(); }
app.UseHttpsRedirection(); app.UseStaticFiles(); app.UseRouting(); app.UseAuthentication(); app.UseAuthorization();
using (var scope = app.Services.CreateScope()) { var db = scope.ServiceProvider.GetRequiredService<AppDbContext>(); var hasher=scope.ServiceProvider.GetRequiredService<IPasswordHasher<AppUser>>(); await db.Database.MigrateAsync(); await SeedData.InitializeAsync(db, hasher); await FeatureSampleData.InitializeAsync(db, hasher); await LegacyTextRepair.RepairDatabaseAsync(db); }
app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");
app.Run();
