using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace PCDiagnostics.Server.Data;

public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : IdentityDbContext<ApplicationUser>(options)
{
    public DbSet<Client> Clients => Set<Client>();
    public DbSet<Machine> Machines => Set<Machine>();
    public DbSet<ScanRecord> ScanRecords => Set<ScanRecord>();
    public DbSet<AlertEvent> AlertEvents => Set<AlertEvent>();
    public DbSet<AlertSettings> AlertSettings => Set<AlertSettings>();
    public DbSet<RemediationAction> RemediationActions => Set<RemediationAction>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<Machine>()
            .HasIndex(m => m.ApiKeyHash)
            .IsUnique();

        builder.Entity<ScanRecord>()
            .HasIndex(s => new { s.MachineId, s.CompletedAt });

        builder.Entity<AlertEvent>()
            .HasIndex(a => a.MachineId);

        builder.Entity<RemediationAction>()
            .HasIndex(r => new { r.MachineId, r.Status });
    }
}
