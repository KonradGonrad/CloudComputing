using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
public static class Sharing
{
    public record Access(string Name, string Role);
    public static void Map(RouteGroupBuilder api)
    {
        api.MapPost("/{id:guid}/access", async (Guid id, Access input, HttpContext ctx, DriveDb db, UserManager<IdentityUser> users) =>
        {
            var actor = ctx.User.Identity!.Name!;
            var doc = await db.Documents.FindAsync(id);
            if (doc?.Owner != actor || doc.Deleted != null)
            {
                await Drive.Record(db, actor, "share", "denied", id);
                return Results.StatusCode(403);
            }
            var user = await Accounts.Lookup(users, input.Name);
            if (user?.UserName == null || user.UserName == actor || input.Role is not ("read" or "update" or "remove"))
                return Results.BadRequest("Choose another account and a valid permission.");
            var grant = await db.Grants.FindAsync(id, user.UserName);
            if (input.Role == "remove") { if (grant != null) db.Grants.Remove(grant); }
            else
            {
                if (grant == null) { grant = new Grant { DocumentId = id, User = user.UserName }; db.Grants.Add(grant); }
                grant.CanUpdate = input.Role == "update";
            }
            await Drive.Record(db, actor, $"share {input.Role} to {user.UserName}", "ok", id);
            return Results.NoContent();
        });
    }
}
