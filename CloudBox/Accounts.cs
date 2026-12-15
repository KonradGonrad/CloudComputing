using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

public static class Accounts
{
    public static async Task Seed(UserManager<IdentityUser> users, IConfiguration config)
    {
        foreach (var account in config.GetSection("Pilot").GetChildren().Take(10))
        {
            if (await users.FindByNameAsync(account.Key) != null) continue;
            var user = new IdentityUser(account.Key);
            var result = await users.CreateAsync(user, account.Value!);
            if (result.Succeeded && account.Key == config["Admin"])
                result = await users.AddClaimAsync(user, new("cloudbox-admin", "yes"));
            if (!result.Succeeded) throw new InvalidOperationException(string.Join(", ", result.Errors.Select(e => e.Code)));
        }
    }

    public record Input(string Name = "", string Password = "", string Email = "", string Token = "", string Id = "", bool Remember = false, bool Enabled = false);
    static IResult Error(IdentityResult r) => Results.BadRequest(string.Join(" ", r.Errors.Select(e => e.Description)));
    public static async Task<IdentityUser?> Lookup(UserManager<IdentityUser> users, string name)
    {
        var key = name.Trim();
        return await users.FindByNameAsync(key) ?? (key.Contains('@') ? await users.FindByEmailAsync(key) : null);
    }

    public static void MapAccounts(this WebApplication app)
    {
        var api = app.MapGroup("/api");
        var emailEnabled = app.Configuration["CloudBoxMode"] == "Local" ||
            !string.IsNullOrWhiteSpace(app.Configuration["Smtp:Host"]) ||
            (app.Configuration["Email:Endpoint"] is { Length: > 0 } && app.Configuration["Email:From"] is { Length: > 0 });
        api.MapGet("/features", () => new { emailEnabled });
        api.MapPost("/register", async (Input i, UserManager<IdentityUser> users, Mailbox mail, DriveDb db) =>
        {
            var name = i.Name.Trim();
            if (!emailEnabled) return Results.BadRequest("Registration requires a configured mail service.");
            var email = i.Email.Trim();
            if (name.Contains('@') || name.Length is < 1 or > 100 ||
                !System.Net.Mail.MailAddress.TryCreate(email, out var address) || address.Address != email ||
                !address.Host.Contains('.') || await Lookup(users, email) != null)
                return Results.BadRequest("Choose a username without @ and an unused email address.");
            var user = new IdentityUser(name) { Email = email };
            var result = await users.CreateAsync(user, i.Password);
            if (!result.Succeeded) return Error(result);
            try { await mail.Link(users, user, false); }
            catch (MailFailure)
            {
                await users.DeleteAsync(user);
                throw;
            }
            await Drive.Record(db, name, "register", "ok");
            return Results.NoContent();
        });
        api.MapPost("/verify", async (Input i, UserManager<IdentityUser> users, DriveDb db) =>
        {
            var user = await users.FindByIdAsync(i.Id);
            if (user == null) return Results.BadRequest("Invalid or expired link.");
            var confirmation = string.IsNullOrEmpty(i.Email)
                ? await users.ConfirmEmailAsync(user, i.Token)
                : !user.EmailConfirmed && await Lookup(users, i.Email) == null
                    ? await users.ChangeEmailAsync(user, i.Email, i.Token)
                    : IdentityResult.Failed();
            if (!confirmation.Succeeded)
                return Results.BadRequest("Invalid or expired link.");
            await Drive.Record(db, user.UserName!, "verify email", "ok");
            return Results.NoContent();
        });
        api.MapPost("/mail", async (Input i, UserManager<IdentityUser> users, Mailbox mail) =>
        {
            var user = await Lookup(users, i.Name);
            if (emailEnabled && user?.Email != null && user.EmailConfirmed == i.Enabled)
                await mail.Link(users, user, i.Enabled);
            return Results.NoContent();
        });
        api.MapPost("/reset", async (Input i, UserManager<IdentityUser> users, DriveDb db) =>
        {
            var user = await users.FindByIdAsync(i.Id);
            if (user?.EmailConfirmed != true) return Results.BadRequest("Invalid link.");
            var result = await users.ResetPasswordAsync(user, i.Token, i.Password);
            if (!result.Succeeded) return Error(result);
            await Drive.Record(db, user.UserName!, "reset password", "ok");
            return Results.NoContent();
        });
        api.MapPost("/login", async (Input i, SignInManager<IdentityUser> sign, Mailbox mail, DriveDb db) =>
        {
            var user = await Lookup(sign.UserManager, i.Name);
            if (user != null && (user.Email == null || user.EmailConfirmed))
            {
                var result = await sign.PasswordSignInAsync(user, i.Password, i.Remember, true);
                if (result.RequiresTwoFactor)
                {
                    var code = await sign.UserManager.GenerateTwoFactorTokenAsync(user, TokenOptions.DefaultEmailProvider);
                    await mail.Send(user, "Sign-in code", $"Your sign-in code is {code}");
                    return Results.Ok(new { challenge = true });
                }
                if (result.Succeeded)
                {
                    await Drive.Record(db, user.UserName!, "login", "ok");
                    return Results.Ok();
                }
            }
            await Drive.Record(db, user?.UserName ?? "(unknown)", "login", "denied");
            return Results.Unauthorized();
        });
        api.MapPost("/code", async (Input i, SignInManager<IdentityUser> sign, DriveDb db) =>
        {
            var user = await sign.GetTwoFactorAuthenticationUserAsync();
            var ok = user != null && user.TwoFactorEnabled && user.EmailConfirmed &&
                (await sign.TwoFactorSignInAsync(TokenOptions.DefaultEmailProvider, i.Token, i.Remember, false)).Succeeded;
            await Drive.Record(db, user?.UserName ?? "(unknown)", "login code", ok ? "ok" : "denied");
            return ok ? Results.Ok() : Results.Unauthorized();
        });
        var auth = api.MapGroup("").RequireAuthorization();
        auth.MapPost("/logout", async (HttpContext ctx, SignInManager<IdentityUser> sign, DriveDb db) =>
        {
            await Drive.Record(db, ctx.User.Identity!.Name!, "logout", "ok");
            await sign.SignOutAsync();
            return Results.NoContent();
        });
        auth.MapGet("/me", async (HttpContext c, UserManager<IdentityUser> users, Limits limits, DriveDb db) =>
        {
            var user = (await users.GetUserAsync(c.User))!;
            return new { name = user.UserName, display = c.User.FindFirst("display")?.Value ?? user.UserName, user.Email, user.EmailConfirmed, user.TwoFactorEnabled,
                admin = c.User.HasClaim("cloudbox-admin", "yes"), limits, used = await Library.Used(db, user.UserName!) };
        });
        auth.MapPost("/profile", async (Input i, HttpContext c, SignInManager<IdentityUser> sign) =>
        {
            var users = sign.UserManager;
            var user = (await users.GetUserAsync(c.User))!;
            var name = i.Name.Trim();
            if (name.Length is < 1 or > 60) return Results.BadRequest("Use 1–60 characters.");
            var old = c.User.FindFirst("display");
            var claim = new System.Security.Claims.Claim("display", name);
            var result = old == null ? await users.AddClaimAsync(user, claim) : await users.ReplaceClaimAsync(user, old, claim);
            if (!result.Succeeded) return Error(result);
            await sign.RefreshSignInAsync(user);
            return Results.NoContent();
        });
        auth.MapPost("/settings", async (Input i, HttpContext c, SignInManager<IdentityUser> sign, DriveDb db, Mailbox mail) =>
        {
            var users = sign.UserManager;
            var user = (await users.GetUserAsync(c.User))!;
            if (!(await sign.CheckPasswordSignInAsync(user, i.Password, true)).Succeeded)
                return Results.BadRequest("Check your current password.");
            IdentityResult result;
            if (i.Name == "password") result = await users.ChangePasswordAsync(user, i.Password, i.Token);
            else if (emailEnabled && i.Name == "email" && !user.EmailConfirmed && System.Net.Mail.MailAddress.TryCreate(i.Email, out var address)
                && address.Address == i.Email && (i.Email == user.Email || await Lookup(users, i.Email) == null))
            {
                // Keep the pilot login usable if sending fails or the mailbox is mistyped.
                var token = await users.GenerateChangeEmailTokenAsync(user, i.Email);
                var link = $"{app.Configuration["PublicUrl"]?.TrimEnd('/') ?? "https://localhost:7443"}/#verify?id={user.Id}&email={Uri.EscapeDataString(i.Email)}&token={Uri.EscapeDataString(token)}";
                await mail.Send(new IdentityUser(user.UserName!) { Email = i.Email }, "Verify your email", $"Verify your email by opening this link:\n{link}", link);
                return Results.NoContent();
            }
            else if (emailEnabled && i.Name == "2fa" && user.EmailConfirmed) result = await users.SetTwoFactorEnabledAsync(user, i.Enabled);
            else return Results.BadRequest("Check your email address and verification status.");
            if (!result.Succeeded) return Error(result);
            await sign.RefreshSignInAsync(user);
            await Drive.Record(db, user.UserName!, "change " + i.Name, "ok");
            return Results.NoContent();
        });
        auth.MapGet("/admin", async (HttpContext c, DriveDb db) =>
        {
            if (!c.User.HasClaim("cloudbox-admin", "yes")) return Results.Forbid();
            var users = await db.Users.Select(u => new { u.Id, u.UserName, u.EmailConfirmed, u.LockoutEnd,
                bytes = db.Revisions.Where(r => db.Documents.Any(d => d.Id == r.DocumentId && d.Owner == u.UserName)).Sum(r => r.Bytes) }).ToListAsync();
            return Results.Ok(new { users, files = await db.Documents.CountAsync(), events = await db.Events.OrderByDescending(e => e.Id).Take(100).ToListAsync() });
        });
        auth.MapPost("/admin", async (Input i, HttpContext c, UserManager<IdentityUser> users, DriveDb db) =>
        {
            var actor = c.User.Identity!.Name!;
            if (!c.User.HasClaim("cloudbox-admin", "yes")) return Results.Forbid();
            var user = await users.FindByIdAsync(i.Id);
            if (user == null || user.UserName == actor) return Results.BadRequest();
            user.LockoutEnd = i.Enabled ? DateTimeOffset.UtcNow.AddYears(100) : null;
            user.AccessFailedCount = 0;
            var result = await users.UpdateSecurityStampAsync(user);
            if (!result.Succeeded) return Error(result);
            await Drive.Record(db, actor, (i.Enabled ? "block " : "unblock ") + user.UserName, "ok");
            return Results.NoContent();
        });
    }
}
