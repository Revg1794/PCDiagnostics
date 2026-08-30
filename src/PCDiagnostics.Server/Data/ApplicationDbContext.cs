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
    public DbSet<DiscoveredDevice> DiscoveredDevices => Set<DiscoveredDevice>();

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

        // (ClientId, Status) serves both the suggestions page and Home's per-client count;
        // (ClientId, MacAddress) is the identity lookup every ingest does. Deliberately NOT unique:
        // two probes on one subnet posting concurrently would turn a benign duplicate into a 500,
        // so identity is enforced in the ingest code instead.
        builder.Entity<DiscoveredDevice>()
            .HasIndex(d => new { d.ClientId, d.Status });

        builder.Entity<DiscoveredDevice>()
            .HasIndex(d => new { d.ClientId, d.MacAddress });

        // Same trap as the AlertEvent FKs above: NetworkDeviceId is optional, and EF's convention
        // for optional relationships is ClientSetNull (Restrict on SQLite) — deleting a monitored
        // device that came from a suggestion would throw an FK violation. Cascading instead means
        // the suggestion goes with it, so the host resurfaces on the next sweep and can be ignored
        // if the delete was meant to be permanent.
        builder.Entity<DiscoveredDevice>()
            .HasOne(d => d.NetworkDevice)
            .WithMany()
            .HasForeignKey(d => d.NetworkDeviceId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
