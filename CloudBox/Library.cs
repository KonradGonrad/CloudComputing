using Microsoft.EntityFrameworkCore;

public class Cleanup(IServiceScopeFactory services, IStorage storage) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken token)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(6));
        do
        {
            using var scope = services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<DriveDb>();
            var cutoff = DateTime.UtcNow.AddDays(-30);
            foreach (var doc in await db.Documents.Where(d => d.Deleted < cutoff).ToListAsync(token))
                await Library.Purge(db, storage, doc);
        } while (await timer.WaitForNextTickAsync(token));
    }
}

public static class Library
{
    public record Change(string Action, Guid? Id = null, Guid? Parent = null, string Name = "", int Version = 0);
    public static Task<long> Used(DriveDb db, string owner) =>
        db.Revisions.Where(r => db.Documents.Any(d => d.Id == r.DocumentId && d.Owner == owner)).SumAsync(r => r.Bytes);

    public static async Task Purge(DriveDb db, IStorage storage, Document doc)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        if (await db.Documents.Where(d => d.Id == doc.Id && d.Deleted == doc.Deleted && d.Deleted != null).ExecuteDeleteAsync() == 0) return;
        await db.Stars.Where(s => s.DocumentId == doc.Id).ExecuteDeleteAsync();
        await db.Grants.Where(g => g.DocumentId == doc.Id).ExecuteDeleteAsync();
        await db.Revisions.Where(v => v.DocumentId == doc.Id).ExecuteDeleteAsync();
        await Drive.Record(db, doc.Owner, "purge", "ok", doc.Id);
        await tx.CommitAsync();
        await storage.Remove(doc.Id);
    }

    public static void MapLibrary(this WebApplication app)
    {
        var api = app.MapGroup("/api").RequireAuthorization();
        api.MapGet("/folders", Sharing.Folders);
        api.MapPost("/folder", async (Change i, HttpContext c, DriveDb db) =>
        {
            var owner = c.User.Identity!.Name!;
            var folders = await db.Folders.Where(f => f.Owner == owner).ToDictionaryAsync(f => f.Id);
            var name = i.Name.Trim();
            if (i.Id is Guid id && !folders.ContainsKey(id)) return Results.Forbid();
            if (i.Action == "delete" && i.Id.HasValue)
            {
                if (folders.Values.Any(f => f.Parent == i.Id) || await db.Documents.AnyAsync(d => d.FolderId == i.Id && d.Deleted == null))
                    return Results.BadRequest("Move files and subfolders first.");
                await db.Documents.Where(d => d.FolderId == i.Id).ExecuteUpdateAsync(s => s.SetProperty(d => d.FolderId, (Guid?)null));
                db.Grants.RemoveRange(db.Grants.Where(g => g.DocumentId == i.Id));
                db.Folders.Remove(folders[i.Id.Value]);
            }
            else
            {
                for (var p = i.Parent; p.HasValue; p = folders[p.Value].Parent)
                    if (p == i.Id || !folders.ContainsKey(p.Value)) return Results.BadRequest("Invalid destination.");
                if (name.Length is < 1 or > 100 || name.Contains('/') ||
                    folders.Values.Any(f => f.Parent == i.Parent && f.Id != i.Id && f.Name == name))
                    return Results.BadRequest("Choose a unique folder name.");
                if (i.Id == null) db.Folders.Add(new Folder(Guid.NewGuid(), owner, name, i.Parent));
                else db.Entry(folders[i.Id.Value]).CurrentValues.SetValues(new { Name = name, Parent = i.Parent });
            }
            await Drive.Record(db, owner, "folder " + i.Action, "ok");
            return Results.NoContent();
        });
        api.MapPost("/change", async (Change i, HttpContext c, DriveDb db, IStorage store, Limits limits) =>
        {
            var actor = c.User.Identity!.Name!;
            var doc = await Drive.Visible(db, actor, (await Sharing.Rights(db, actor)).Keys.ToArray()).SingleOrDefaultAsync(d => d.Id == i.Id);
            if (doc == null) return Results.NotFound();
            if (i.Action == "star" && doc.Deleted == null)
            {
                var star = await db.Stars.FindAsync(doc.Id, actor);
                if (star == null) db.Stars.Add(new Star(doc.Id, actor)); else db.Stars.Remove(star);
            }
            else if (doc.Owner != actor) return Results.Forbid();
            else if (doc.Deleted != null)
            {
                if (i.Action == "purge")
                {
                    await Purge(db, store, doc);
                    return Results.NoContent();
                }
                if (i.Action != "restore") return Results.BadRequest();
                doc.Deleted = null;
            }
            else switch (i.Action)
            {
                case "trash": doc.Deleted = DateTime.UtcNow; break;
                case "move":
                    if (i.Parent != null && !await db.Folders.AnyAsync(f => f.Id == i.Parent && f.Owner == actor)) return Results.Forbid();
                    doc.FolderId = i.Parent;
                    break;
                case "rename":
                    var name = i.Name.Trim();
                    if (name.Length > 200 || name.Contains('/') || !string.Equals(Path.GetExtension(name), Path.GetExtension(doc.Name), StringComparison.OrdinalIgnoreCase))
                        return Results.BadRequest("Keep the original file extension.");
                    doc.Name = name;
                    break;
                case "version":
                    var rev = await db.Revisions.SingleOrDefaultAsync(r => r.DocumentId == doc.Id && r.Number == i.Version);
                    if (rev == null || await Used(db, actor) + rev.Bytes > limits.Quota) return Results.BadRequest("Version unavailable or quota exceeded.");
                    var number = await db.Revisions.Where(r => r.DocumentId == doc.Id).MaxAsync(r => r.Number);
                    db.Revisions.Add(new Revision { DocumentId = doc.Id, StorageId = rev.StorageId, Bytes = rev.Bytes, Number = number + 1 });
                    break;
                default: return Results.BadRequest();
            }
            await Drive.Record(db, actor, i.Action, "ok", doc.Id);
            return Results.NoContent();
        });
    }
}
