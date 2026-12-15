using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;
bool hostedDisk = config["CloudBoxMode"] == "AppServiceDisk";
bool local = hostedDisk || config["CloudBoxMode"] == "Local";
string data = Path.GetFullPath(config["DataDirectory"] ?? "App_Data");
if (local) Directory.CreateDirectory(data);
builder.Services.AddDbContext<DriveDb>(options =>
{
    if (local) options.UseSqlite($"Data Source={Path.Combine(data, "drive.db")}");
    else options.UseSqlServer(config.GetConnectionString("Sql") ?? throw new InvalidOperationException("Set ConnectionStrings__Sql or CloudBoxMode=Local."));
});
builder.Services.AddSingleton<IStorage>(_ => local ? new DiskStorage(Path.Combine(data, "files")) :
    new BlobStorage(config.GetConnectionString("Storage") ?? throw new InvalidOperationException("Configure Blob Storage.")));
builder.Services.AddIdentity<IdentityUser, IdentityRole>().AddEntityFrameworkStores<DriveDb>().AddDefaultTokenProviders();
builder.Services.ConfigureApplicationCookie(o =>
{
    o.Cookie.HttpOnly = true;
    o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    o.Cookie.SameSite = SameSiteMode.Strict;
    o.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = 401; return Task.CompletedTask; };
    o.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = 403; return Task.CompletedTask; };
});
builder.Services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.Zero);
builder.Services.Configure<IdentityOptions>(o => o.Lockout.MaxFailedAccessAttempts = 5);
var limits = new Limits(config.GetValue<long>("MaxFileBytes", 20000000), config.GetValue<long>("QuotaBytes", 1000000000));
builder.Services.AddSingleton(limits);
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = limits.File + 65536);
builder.Services.Configure<Microsoft.AspNetCore.Http.Features.FormOptions>(o => o.MultipartBodyLengthLimit = limits.File);
builder.Services.AddSingleton<Mailbox>();
builder.Services.AddHostedService<Cleanup>();
builder.Services.AddAuthorization();
var app = builder.Build();
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<DriveDb>();
    if (hostedDisk)
    {
        // App Service mounts /home as shared storage. Keep SQLite on one instance without WAL.
        await db.Database.OpenConnectionAsync();
        await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=DELETE");
    }
    await db.Database.EnsureCreatedAsync();
    if (local) await db.Upgrade();
    await Accounts.Seed(scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>(), config);
}
if (local && !hostedDisk) app.UseHttpsRedirection(); // App Service enforces HTTPS at its front end.
app.Use(async (ctx, next) =>
{
    ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
    ctx.Response.Headers["Content-Security-Policy"] = "default-src 'self'; img-src 'self' data:; style-src 'self' 'unsafe-inline'; frame-ancestors 'self'; object-src 'none'";
    await next();
});
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
var writes = new SemaphoreSlim(1);
app.Use(async (ctx, next) =>
{
    if (ctx.Request.Method == "POST" && ctx.Request.Headers["X-CloudBox"] != "1")
    { ctx.Response.StatusCode = 400; return; }
    ctx.Response.Headers.CacheControl = "no-store";
    // Serialize file mutations so quota and folder checks stay consistent.
    if (ctx.Request.Method == "POST" && ctx.User.Identity?.IsAuthenticated == true &&
        (ctx.Request.Path.StartsWithSegments("/api/files") || ctx.Request.Path == "/api/change" || ctx.Request.Path == "/api/folder"))
    {
        if (ctx.Request.HasFormContentType)
        {
            try { await ctx.Request.ReadFormAsync(ctx.RequestAborted); }
            catch (InvalidDataException) { ctx.Response.StatusCode = 413; return; }
        }
        await writes.WaitAsync(ctx.RequestAborted);
        try { await next(); }
        finally { writes.Release(); }
    }
    else
    {
        try { await next(); }
        catch (MailFailure failure)
        {
            ctx.Response.StatusCode = failure.Status;
            await ctx.Response.WriteAsJsonAsync(failure.Message);
        }
    }
});
app.MapGet("/health", () => Results.Ok(new { status = "ready" }));
app.MapAccounts();
app.MapDrive();
app.MapLibrary();
app.Run();
