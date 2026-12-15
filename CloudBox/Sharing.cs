using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
public static class Sharing
{
    public record Access(string Name, string Role);
    // Grant.DocumentId is the existing on-disk key. It may now point to either resource type.
    // Recompute on every request so a move or revocation also covers existing versions.
    public static async Task<Dictionary<Guid, bool>> Rights(DriveDb db, string actor)
    {
        var rights = await db.Grants.Where(g => g.User == actor).ToDictionaryAsync(g => g.DocumentId, g => g.CanUpdate);
        if (rights.Count == 0) return rights;
        var tree = await db.Folders.AsNoTracking().Select(f => new { f.Id, f.Parent }).ToListAsync();
        var children = tree.Where(f => f.Parent != null).ToLookup(f => f.Parent!.Value, f => f.Id);
        var queue = new Queue<Guid>(rights.Keys);
        while (queue.TryDequeue(out var id))
            foreach (var child in children[id])
                if (!rights.TryGetValue(child, out var current) || (!current && rights[id]))
                {
                    rights[child] = rights[id];
                    queue.Enqueue(child);
                }
        return rights;
    }

    public static async Task<IResult> Folders(HttpContext ctx, DriveDb db)
    {
        var actor = ctx.User.Identity!.Name!;
        var rights = await Rights(db, actor);
        var ids = rights.Keys.ToArray();
        var folders = await db.Folders.Where(f => f.Owner == actor || ids.Contains(f.Id)).OrderBy(f => f.Name).ToListAsync();
        var direct = (await db.Grants.Where(g => db.Folders.Any(f => f.Id == g.DocumentId && f.Owner == actor))
            .ToListAsync()).ToLookup(g => g.DocumentId);
        return Results.Ok(folders.Select(f => new {
            f.Id, f.Name, f.Owner,
            parent = f.Owner == actor || f.Parent is Guid p && rights.ContainsKey(p) ? f.Parent : null,
            canUpdate = f.Owner == actor || rights.GetValueOrDefault(f.Id),
            grants = direct[f.Id].Select(g => new { g.User, g.CanUpdate })
        }));
    }

    public static void Map(RouteGroupBuilder api)
    {
        api.MapPost("/{id:guid}/access", async (Guid id, Access input, HttpContext ctx, DriveDb db, UserManager<IdentityUser> users) =>
        {
            var actor = ctx.User.Identity!.Name!;
            var doc = await db.Documents.FindAsync(id);
            var owns = doc != null ? doc.Owner == actor && doc.Deleted == null :
                await db.Folders.AnyAsync(f => f.Id == id && f.Owner == actor);
            if (!owns)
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
