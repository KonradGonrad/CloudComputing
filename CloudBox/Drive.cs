using Microsoft.EntityFrameworkCore;

public static class Drive
{

    static readonly string[] Extensions = [".pdf", ".docx", ".jpg", ".jpeg", ".png"];
    static string Actor(HttpContext c) => c.User.Identity!.Name!;
    public static IQueryable<Document> Visible(DriveDb db, string actor, Guid[] allowed) =>
        db.Documents.Where(d => d.Owner == actor || d.Deleted == null &&
            (allowed.Contains(d.Id) || d.FolderId.HasValue && allowed.Contains(d.FolderId.Value)));

    public static void MapDrive(this WebApplication app)
    {
        var api = app.MapGroup("/api/files").RequireAuthorization();
        api.MapGet("", async (DriveDb db, HttpContext c) =>
        {
            var actor = Actor(c);
            var rights = await Sharing.Rights(db, actor);
            var allowed = rights.Keys.ToArray();
            var editors = rights.Where(r => r.Value).Select(r => r.Key).ToArray();
            var files = await Visible(db, actor, allowed).OrderBy(f => f.Name).Select(f => new {
                f.Id, f.Name, f.Owner, f.Deleted, folderId = f.Owner == actor || (f.FolderId.HasValue && allowed.Contains(f.FolderId.Value)) ? f.FolderId : null,
                star = db.Stars.Any(s => s.DocumentId == f.Id && s.User == actor),
                grants = db.Grants.Where(g => g.DocumentId == f.Id && db.Documents.Any(d => d.Id == g.DocumentId && d.Owner == actor)).Select(g => new { g.User, g.CanUpdate }).ToList(),
                canUpdate = f.Owner == actor || editors.Contains(f.Id) || f.FolderId.HasValue && editors.Contains(f.FolderId.Value),
                versions = db.Revisions.Where(v => v.DocumentId == f.Id).OrderByDescending(v => v.Number).Select(v => new { v.Number, v.Bytes, v.Created }).ToList()
            }).ToListAsync();
            await Record(db, actor, "list", "ok");
            return Results.Ok(files);
        });
        api.MapPost("", (DriveDb db, IStorage store, HttpContext c) => Upload(null, db, store, c));
        api.MapPost("/{id:guid}/versions", (Guid id, DriveDb db, IStorage store, HttpContext c) => Upload(id, db, store, c));
        api.MapGet("/{id:guid}/versions/{number:int}", Download);
        Sharing.Map(api);
        app.MapGet("/api/log", async (DriveDb db, HttpContext ctx) => await db.Events.AsNoTracking()
            .Where(e => e.Actor == Actor(ctx) || db.Documents.Any(d => d.Owner == Actor(ctx) && d.Id == e.DocumentId))
            .OrderByDescending(e => e.Id).Take(100).ToListAsync()).RequireAuthorization();
    }

    public static async Task Record(DriveDb db, string actor, string operation, string result, Guid? id = null, int? version = null)
    {
        db.Events.Add(new Audit { Actor = actor, Operation = operation, Result = result, DocumentId = id, Version = version });
        await db.SaveChangesAsync();
    }

    static async Task<IResult> Download(Guid id, int number, DriveDb db, IStorage store, HttpContext c)
    {
        var actor = Actor(c);
        var doc = await Visible(db, actor, (await Sharing.Rights(db, actor)).Keys.ToArray()).SingleOrDefaultAsync(d => d.Id == id && d.Deleted == null);
        var rev = doc == null ? null : await db.Revisions.SingleOrDefaultAsync(v => v.DocumentId == id && v.Number == number);
        if (doc == null || rev == null)
        {
            await Record(db, actor, "download", "denied or missing", id, number);
            return Results.NotFound();
        }
        var stream = await store.Open(id, rev.StorageId, c.RequestAborted);
        await Record(db, actor, "download opened", "ok", id, number);
        if (c.Request.Query.ContainsKey("preview"))
        {
            var type = Path.GetExtension(doc.Name).ToLowerInvariant() switch
            {
                ".jpg" or ".jpeg" => "image/jpeg", ".png" => "image/png", ".pdf" => "application/pdf", _ => "application/octet-stream"
            };
            return Results.File(stream, type);
        }
        return Results.File(stream, "application/octet-stream", doc.Name);
    }

    static async Task<IResult> Upload(Guid? id, DriveDb db, IStorage store, HttpContext c)
    {
        string actor = Actor(c), action = id.HasValue ? "update" : "upload";
        var doc = id.HasValue ? await db.Documents.FindAsync(id.Value) : null;
        var rights = doc != null && doc.Owner != actor ? await Sharing.Rights(db, actor) : new Dictionary<Guid,bool>();
        if (id.HasValue && (doc == null || doc.Deleted != null || doc.Owner != actor &&
            !rights.GetValueOrDefault(doc.Id) && !(doc.FolderId is Guid folderId && rights.GetValueOrDefault(folderId))))
        {
            await Record(db, actor, action, "denied", id);
            return Results.StatusCode(403);
        }
        var file = c.Request.HasFormContentType ? (await c.Request.ReadFormAsync()).Files.GetFile("file") : null;
        var name = Path.GetFileName(file?.FileName ?? "");
        var limits = c.RequestServices.GetRequiredService<Limits>();
        if (file == null || file.Length < 1 || file.Length > limits.File || name.Length > 200 ||
            !Extensions.Contains(Path.GetExtension(name), StringComparer.OrdinalIgnoreCase) ||
            doc != null && !string.Equals(Path.GetExtension(name), Path.GetExtension(doc.Name), StringComparison.OrdinalIgnoreCase))
        {
            await Record(db, actor, action, "invalid file", id);
            return Results.BadRequest("Choose a supported file within your upload limit. Updates must retain the extension.");
        }
        var target = doc ?? new Document { Id = Guid.NewGuid(), Owner = actor, Name = name };
        if (doc == null && c.Request.Query.TryGetValue("folder", out var folder))
        {
            if (!Guid.TryParse(folder, out var parent) || !await db.Folders.AnyAsync(f => f.Owner == actor && f.Id == parent))
                return Results.BadRequest("Invalid folder.");
            target.FolderId = parent;
        }
        if (await Library.Used(db, target.Owner) + file.Length > limits.Quota) return Results.BadRequest("Storage quota exceeded.");
        var number = (await db.Revisions.Where(v => v.DocumentId == target.Id).MaxAsync(v => (int?)v.Number) ?? 0) + 1;
        using var source = file.OpenReadStream();
        string key;
        try { key = await store.Put(target.Id, source, c.RequestAborted); }
        catch (Exception) when (!c.RequestAborted.IsCancellationRequested)
        {
            await Record(db, actor, action, "storage error", target.Id);
            return Results.StatusCode(503);
        }
        if (doc == null) db.Documents.Add(target);
        db.Revisions.Add(new Revision { DocumentId = target.Id, Number = number, StorageId = key, Bytes = file.Length });
        try { await Record(db, actor, action, "ok", target.Id, number); }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            await Record(db, actor, action, "metadata conflict", target.Id);
            return Results.Conflict("Reload the file and retry.");
        }
        return Results.Ok(new { target.Id, number });
    }
}
