using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

public class DriveDb(DbContextOptions<DriveDb> options) : IdentityDbContext<IdentityUser>(options)
{
    public DbSet<Document> Documents => Set<Document>();
    public DbSet<Revision> Revisions => Set<Revision>();
    public DbSet<Grant> Grants => Set<Grant>();
    public DbSet<Audit> Events => Set<Audit>();
    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);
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
