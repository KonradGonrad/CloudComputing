using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;
bool local = config["CloudBoxMode"] == "Local";
string data = Path.GetFullPath(config["DataDirectory"] ?? "App_Data");
if (local) Directory.CreateDirectory(data);
builder.Services.AddDbContext<DriveDb>(options =>
{
    if (local) options.UseSqlite($"Data Source={Path.Combine(data, "drive.db")}");
    else options.UseSqlServer(config.GetConnectionString("Sql") ?? throw new InvalidOperationException("Set ConnectionStrings__Sql or CloudBoxMode=Local."));
});
builder.Services.AddSingleton<IStorage>(_ => local ? new DiskStorage(Path.Combine(data, "files")) :
    new BlobStorage(config.GetConnectionString("Storage") ?? throw new InvalidOperationException("Configure Blob Storage.")));
builder.Services.AddIdentity<IdentityUser, IdentityRole>().AddEntityFrameworkStores<DriveDb>();
builder.Services.ConfigureApplicationCookie(o =>
{
    o.Cookie.HttpOnly = true;
    o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    o.Cookie.SameSite = SameSiteMode.Strict;
    o.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = 401; return Task.CompletedTask; };
    o.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = 403; return Task.CompletedTask; };
});
builder.Services.AddAuthorization();
var app = builder.Build();
using (var scope = app.Services.CreateScope())
{
    await scope.ServiceProvider.GetRequiredService<DriveDb>().Database.EnsureCreatedAsync();
    await Accounts.Seed(scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>(), config);
}
app.UseHttpsRedirection();
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.Use(async (ctx, next) =>
{
    if (ctx.Request.Method == "POST" && ctx.Request.Headers["X-CloudBox"] != "1")
    { ctx.Response.StatusCode = 400; return; }
    ctx.Response.Headers.CacheControl = "no-store";
    await next();
});
app.MapGet("/health", () => Results.Ok(new { status = "ready" }));
app.MapAccounts();
app.MapDrive();
app.Run();
