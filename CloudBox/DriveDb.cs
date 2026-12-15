using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

public class DriveDb(DbContextOptions<DriveDb> options) : IdentityDbContext<IdentityUser>(options)
{
    public DbSet<Document> Documents => Set<Document>();
    public DbSet<Revision> Revisions => Set<Revision>();
    public DbSet<Grant> Grants => Set<Grant>();
    public DbSet<Audit> Events => Set<Audit>();
    public DbSet<Folder> Folders => Set<Folder>();
    public DbSet<Star> Stars => Set<Star>();
    public async Task Upgrade()
    {
        await using var tx = await Database.BeginTransactionAsync();
        var columns = await Database.SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('Documents')").ToListAsync();
        if (!columns.Contains("FolderId")) await Database.ExecuteSqlRawAsync("ALTER TABLE Documents ADD FolderId TEXT");
        if (!columns.Contains("Deleted")) await Database.ExecuteSqlRawAsync("ALTER TABLE Documents ADD Deleted TEXT");
        await Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS Folders(Id TEXT PRIMARY KEY, Owner TEXT NOT NULL, Name TEXT NOT NULL, Parent TEXT);
            CREATE TABLE IF NOT EXISTS Stars(DocumentId TEXT, User TEXT, PRIMARY KEY(DocumentId, User));
            CREATE UNIQUE INDEX IF NOT EXISTS UniqueEmail ON AspNetUsers(NormalizedEmail) WHERE NormalizedEmail IS NOT NULL;
            """);
        await tx.CommitAsync();
    }
    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);
        if (Database.IsSqlServer())
            b.Entity<IdentityUser>().HasIndex(u => u.NormalizedEmail).IsUnique().HasFilter("[NormalizedEmail] IS NOT NULL");
        b.Entity<Star>().HasKey(s => new { s.DocumentId, s.User });
        b.Entity<Document>().Property(d => d.Deleted).HasConversion(
            value => value, value => DateTime.SpecifyKind(value!.Value, DateTimeKind.Utc));
        // Both database providers store UTC timestamps without preserving DateTime.Kind.
        b.Entity<Revision>().Property(r => r.Created).HasConversion(
            value => value, value => DateTime.SpecifyKind(value, DateTimeKind.Utc));
        b.Entity<Audit>().Property(e => e.Utc).HasConversion(
            value => value, value => DateTime.SpecifyKind(value, DateTimeKind.Utc));
        b.Entity<Grant>().HasKey(g => new { g.DocumentId, g.User });
        b.Entity<Revision>().HasIndex(r => new { r.DocumentId, r.Number }).IsUnique();
    }
}

public class Document
{
    public Guid Id { get; set; }
    public required string Owner { get; set; }
    public Guid? FolderId { get; set; }
    public DateTime? Deleted { get; set; }
    public required string Name { get; set; }
}

public class Revision
{
    public long Id { get; set; }
    public Guid DocumentId { get; set; }
    public int Number { get; set; }
    public required string StorageId { get; set; }
    public long Bytes { get; set; }
    public DateTime Created { get; set; } = DateTime.UtcNow;
}

public class Grant
{
    public Guid DocumentId { get; set; }
    public required string User { get; set; }
    public bool CanUpdate { get; set; }
}

public class Audit
{
    public long Id { get; set; }
    public DateTime Utc { get; set; } = DateTime.UtcNow;
    public required string Actor { get; set; }
    public required string Operation { get; set; }
    public required string Result { get; set; }
    public Guid? DocumentId { get; set; }
    public int? Version { get; set; }
}

public record Folder(Guid Id, string Owner, string Name, Guid? Parent);
public record Star(Guid DocumentId, string User);
public record Limits(long File, long Quota);
