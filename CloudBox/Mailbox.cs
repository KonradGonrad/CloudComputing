using Azure;
using Azure.Communication.Email;
using Azure.Identity;
using System.Net;
using System.Net.Mail;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

public class MailFailure(string message, int status) : Exception(message)
{
    public int Status { get; } = status;
}

public class Mailbox(IConfiguration config, IServiceScopeFactory scopes, ILogger<Mailbox> logger)
{
    private readonly EmailClient? azure = config["Email:Endpoint"] is string endpoint
        ? new EmailClient(new Uri(endpoint), new ManagedIdentityCredential(ManagedIdentityId.SystemAssigned)) : null;
    private readonly SemaphoreSlim gate = new(1, 1);

    // Keep the reservation across restarts. A failed attempt still counts toward the limit.
    private async Task Reserve(IdentityUser user)
    {
        await gate.WaitAsync();
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<DriveDb>();
            var now = DateTime.UtcNow;
            var month = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
            var events = db.Events.Where(e => e.Operation == "email request");
            if (await events.CountAsync(e => e.Utc >= month) >= config.GetValue("Email:MonthlyLimit", 1000)
                || await events.CountAsync(e => e.Utc > now.AddHours(-1)) >= 60
                || await events.CountAsync(e => e.Actor == user.UserName && e.Utc > now.AddMinutes(-10)) >= 5)
                throw new MailFailure("Too many email requests. Please try again later.", 429);
            await Drive.Record(db, user.UserName!, "email request", "queued");
        }
        finally { gate.Release(); }
    }

    public async Task Send(IdentityUser user, string subject, string body, string? link = null)
    {
        var title = "CloudBox · " + subject;
        try
        {
            if (azure != null)
            {
                await Reserve(user);
                var html = $"<h2>CloudBox</h2><p>{WebUtility.HtmlEncode(subject)}</p>" +
                    (link == null ? $"<p>{WebUtility.HtmlEncode(body)}</p>" :
                     $"<p><a href=\"{WebUtility.HtmlEncode(link)}\">{WebUtility.HtmlEncode(subject)}</a></p>") +
                    "<p>If you didn't request this message, you can ignore it.</p>";
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
                var operation = await azure.SendAsync(WaitUntil.Completed, config["Email:From"]!,
                    user.Email!, title, html, body, timeout.Token);
                if (operation.Value.Status != EmailSendStatus.Succeeded)
                    throw new MailFailure("Mail service unavailable. Please retry.", 503);
                return;
            }

            using var smtp = new SmtpClient(config["Smtp:Host"] ?? "127.0.0.1", config.GetValue("Smtp:Port", 1025));
            smtp.EnableSsl = config.GetValue("Smtp:Tls", false);
            if (config["Smtp:User"] is string login)
                smtp.Credentials = new NetworkCredential(login, config["Smtp:Password"]);
            using var mail = new MailMessage(config["Smtp:From"] ?? "hello@cloudbox.local", user.Email!, title, body);
            await smtp.SendMailAsync(mail);
        }
        catch (Exception ex) when (ex is RequestFailedException or AuthenticationFailedException or SmtpException or OperationCanceledException or HttpRequestException)
        {
            logger.LogWarning("Email failed: {Type} {Status}", ex.GetType().Name, (ex as RequestFailedException)?.Status);
            throw new MailFailure("Mail service unavailable. Please retry or request a new link.", 503);
        }
    }

    public async Task Link(UserManager<IdentityUser> users, IdentityUser user, bool reset)
    {
        var token = reset ? await users.GeneratePasswordResetTokenAsync(user) : await users.GenerateEmailConfirmationTokenAsync(user);
        var title = reset ? "Reset your password" : "Verify your email";
        var url = config["PublicUrl"] ?? "https://localhost:7443";
        var link = $"{url.TrimEnd('/')}/#{(reset ? "reset" : "verify")}?id={user.Id}&token={Uri.EscapeDataString(token)}";
        await Send(user, title, $"{title} by opening this link:\n{link}", link);
    }
}
