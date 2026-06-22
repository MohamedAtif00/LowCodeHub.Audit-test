using LowCodeHub.QueryableExtensions.Entities;
using LowCodeHub.QueryableExtensions.Extensions;
using Microsoft.EntityFrameworkCore;

namespace LowCodeHub.Audit_test.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<AuditTrailEntity> AuditTrail => Set<AuditTrailEntity>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Order>(entity =>
        {
            entity.ToTable("Orders");
            entity.Property(o => o.CustomerName).HasMaxLength(200).IsRequired();
            entity.Property(o => o.Status).HasMaxLength(50).IsRequired();
            entity.Property(o => o.Total).HasPrecision(18, 2);
            entity.Property(o => o.InternalNotes).HasMaxLength(2000);
            entity.IsAuditable();
            entity.Property(o => o.InternalNotes).IgnoreFromAudit();
        });

        model.ConfigureAuditTrail();
    }
}
