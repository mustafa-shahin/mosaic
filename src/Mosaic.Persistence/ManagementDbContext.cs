using Microsoft.EntityFrameworkCore;
using Mosaic.Domain.Auditing;
using Mosaic.Domain.Identity;
using Mosaic.Domain.Secrets;
using Mosaic.Domain.Servers;
using Mosaic.Domain.Settings;
using Npgsql;

namespace Mosaic.Persistence;

public sealed class ManagementDbContext(DbContextOptions<ManagementDbContext> options)
    : DbContext(options)
{
    public DbSet<User> Users => Set<User>();

    public DbSet<Role> Roles => Set<Role>();

    public DbSet<SessionToken> SessionTokens => Set<SessionToken>();

    public DbSet<InstanceSettings> InstanceSettings => Set<InstanceSettings>();

    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    public DbSet<Secret> Secrets => Set<Secret>();

    public DbSet<EncryptionState> EncryptionState => Set<EncryptionState>();

    public DbSet<SshKey> SshKeys => Set<SshKey>();

    // one commit for the change and its row, so no change is saved without its record
    public Task<int> SaveChangesAsync(AuditEntry auditEntry, CancellationToken cancellationToken)
    {
        AuditEntries.Add(auditEntry);

        return SaveChangesAsync(cancellationToken);
    }

    // true when a unique index refused the save; asked here, so no use case has to know a type of the database driver
    public static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };

    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.ApplyConfigurationsFromAssembly(typeof(ManagementDbContext).Assembly);
}
