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
    public DbSet<NetworkDevice> NetworkDevices => Set<NetworkDevice>();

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

        builder.Entity<AlertEvent>()
            .HasIndex(a => a.NetworkDeviceId);

        // Cascade must be explicit now that these FKs are nullable: EF's convention for OPTIONAL
        // relationships is ClientSetNull (Restrict at the database), which would make deleting a
        // machine or device with alert history throw an FK violation — the original required
        // MachineId cascaded by convention, and this preserves that behavior for both owners.
        builder.Entity<AlertEvent>()
            .HasOne(a => a.Machine)
            .WithMany()
            .HasForeignKey(a => a.MachineId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Entity<AlertEvent>()
            .HasOne(a => a.NetworkDevice)
            .WithMany()
            .HasForeignKey(a => a.NetworkDeviceId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Entity<RemediationAction>()
            .HasIndex(r => new { r.MachineId, r.Status });
    }
}
