using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

public static class Accounts
{
    public record Login(string Name, string Password);
    public static async Task Seed(UserManager<IdentityUser> users, IConfiguration config)
    {
        foreach (var account in config.GetSection("Pilot").GetChildren().Take(10))
        {
            if (await users.FindByNameAsync(account.Key) != null) continue;
            var result = await users.CreateAsync(new IdentityUser(account.Key), account.Value!);
            if (!result.Succeeded) throw new InvalidOperationException(string.Join(", ", result.Errors.Select(e => e.Code)));
        }
    }

    public static void MapAccounts(this WebApplication app)
    {
        app.MapPost("/api/register", async (Login input, UserManager<IdentityUser> users, SignInManager<IdentityUser> sign) =>
        {
            var name = input.Name?.Trim();
            if (string.IsNullOrEmpty(name) || name.Length > 256 || string.IsNullOrEmpty(input.Password))
                return Results.BadRequest("Enter a valid account name and password.");

            var user = new IdentityUser(name);
            var result = await users.CreateAsync(user, input.Password);
            if (!result.Succeeded)
                return Results.BadRequest(string.Join(" ", result.Errors.Select(error => error.Description)));

            await sign.SignInAsync(user, isPersistent: false);
            return Results.NoContent();
        });
        app.MapPost("/api/login", async (Login input, SignInManager<IdentityUser> sign, DriveDb db) =>
        {
            var user = await sign.UserManager.FindByNameAsync(input.Name);
            var success = user != null && (await sign.PasswordSignInAsync(user, input.Password, false, true)).Succeeded;
            db.Events.Add(new Audit { Actor = user?.UserName ?? "(unknown)", Operation = "login", Result = success ? "ok" : "denied" });
            await db.SaveChangesAsync();
            return success ? Results.Ok() : Results.Unauthorized();
        });
        app.MapPost("/api/logout", async (HttpContext ctx, SignInManager<IdentityUser> sign, DriveDb db) =>
        {
            db.Events.Add(new Audit { Actor = ctx.User.Identity!.Name!, Operation = "logout", Result = "ok" });
            await db.SaveChangesAsync();
            await sign.SignOutAsync();
            return Results.NoContent();
        }).RequireAuthorization();
        app.MapGet("/api/me", (HttpContext ctx) => new { name = ctx.User.Identity!.Name }).RequireAuthorization();
    }
}
