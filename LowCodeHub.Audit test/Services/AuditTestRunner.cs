using System.Text.Json;
using LowCodeHub.Audit_test.Data;
using LowCodeHub.Audit_test.Specifications;
using LowCodeHub.QueryableExtensions.Abstractions;
using LowCodeHub.QueryableExtensions.Entities;
using LowCodeHub.QueryableExtensions.Models;
using Microsoft.EntityFrameworkCore;

namespace LowCodeHub.Audit_test.Services;

public sealed record AuditTestStep(string Name, bool Passed, string? Details);

public sealed record AuditTestReport(
    bool AllPassed,
    IReadOnlyList<AuditTestStep> Steps,
    IReadOnlyList<AuditTrailEntity> AuditEntries,
    Guid? OrderId);

public sealed class AuditTestRunner(
    IAuditedRepository<Order> orders,
    AppDbContext db,
    ILogger<AuditTestRunner> logger)
{
    public async Task<AuditTestReport> RunAsync(CancellationToken ct = default)
    {
        var steps = new List<AuditTestStep>();
        var correlationId = Guid.NewGuid().ToString("N");
        var orderId = Guid.NewGuid();

        await db.Database.EnsureDeletedAsync(ct);
        await db.Database.EnsureCreatedAsync(ct);

        var insertAuditCountBefore = await db.AuditTrail.CountAsync(ct);

        var order = new Order
        {
            Id = orderId,
            CustomerName = "Acme Corp",
            Status = "Open",
            Total = 100m,
            InternalNotes = "secret-internal-note"
        };

        orders.Add(new AddOrderSpec(order));
        await orders.SaveChangesAsync(ct);

        var insertAudit = await WaitForAuditAsync(
            insertAuditCountBefore + 1,
            a => a.EntityId == orderId.ToString() && a.Action == nameof(AuditAction.Insert),
            ct);

        steps.Add(Assert(
            "Insert creates audit row",
            insertAudit is not null,
            insertAudit is null ? "No Insert audit row found." : null));

        steps.Add(Assert(
            "Insert audit captures ChangedBy",
            insertAudit?.ChangedBy == "audit-test-user",
            $"Expected ChangedBy 'audit-test-user', got '{insertAudit?.ChangedBy}'."));

        steps.Add(Assert(
            "Insert audit excludes InternalNotes (IgnoreFromAudit)",
            insertAudit?.NewValues is not null && !insertAudit.NewValues.Contains("InternalNotes", StringComparison.OrdinalIgnoreCase),
            "InternalNotes should not appear in NewValues JSON."));

        steps.Add(Assert(
            "Insert audit includes auditable fields",
            insertAudit?.NewValues?.Contains("Acme Corp", StringComparison.Ordinal) == true
                && insertAudit.NewValues.Contains("Open", StringComparison.Ordinal),
            "NewValues should contain CustomerName and Status."));

        var updateAuditCountBefore = await db.AuditTrail.CountAsync(ct);

        using (AuditScope.Begin(reason: "Quarter-end price correction", correlationId: correlationId))
        {
            AuditScope.Tag("ticket", "OPS-TEST-001");
            await orders.UpdateAsync(new OrderByIdSpec(orderId), new IncreaseTotalSpec(50m), ct);
        }

        var updateAudit = await WaitForAuditAsync(
            updateAuditCountBefore + 1,
            a => a.EntityId == orderId.ToString() && a.Action == nameof(AuditAction.Update),
            ct);

        steps.Add(Assert(
            "Set-based update creates audit row",
            updateAudit is not null,
            updateAudit is null ? "No Update audit row found." : null));

        steps.Add(Assert(
            "Update audit captures AuditScope reason",
            updateAudit?.Reason == "Quarter-end price correction",
            $"Expected reason 'Quarter-end price correction', got '{updateAudit?.Reason}'."));

        steps.Add(Assert(
            "Update audit captures correlation id",
            updateAudit?.CorrelationId == correlationId,
            $"Expected correlation '{correlationId}', got '{updateAudit?.CorrelationId}'."));

        steps.Add(Assert(
            "Update audit captures enricher metadata",
            updateAudit?.Metadata?.Contains("tenant", StringComparison.OrdinalIgnoreCase) == true
                && updateAudit.Metadata.Contains("audit-test-tenant", StringComparison.Ordinal),
            "Metadata should contain tenant from IAuditEnricher."));

        steps.Add(Assert(
            "Update audit records changed columns",
            updateAudit?.ChangedColumns?.Contains("Total", StringComparison.OrdinalIgnoreCase) == true,
            $"ChangedColumns should include Total. Got: {updateAudit?.ChangedColumns}"));

        var deleteAuditCountBefore = await db.AuditTrail.CountAsync(ct);
        await orders.RemoveAsync(new OrderByIdSpec(orderId), ct);

        var deleteAudit = await WaitForAuditAsync(
            deleteAuditCountBefore + 1,
            a => a.EntityId == orderId.ToString() && a.Action == nameof(AuditAction.Delete),
            ct);

        steps.Add(Assert(
            "Set-based delete creates audit row",
            deleteAudit is not null,
            deleteAudit is null ? "No Delete audit row found." : null));

        steps.Add(Assert(
            "Delete audit has OldValues but no NewValues",
            deleteAudit?.OldValues is not null && deleteAudit.NewValues is null,
            "Delete should snapshot OldValues only."));

        steps.Add(Assert(
            "Entity row was physically deleted",
            !await db.Orders.AnyAsync(o => o.Id == orderId, ct),
            "Order should no longer exist in Orders table."));

        var allEntries = await db.AuditTrail
            .Where(a => a.EntityId == orderId.ToString())
            .OrderBy(a => a.ChangedAt)
            .ToListAsync(ct);

        steps.Add(Assert(
            "Full lifecycle produced 3 audit entries (Insert, Update, Delete)",
            allEntries.Count == 3,
            $"Expected 3 entries, found {allEntries.Count}."));

        var allPassed = steps.All(s => s.Passed);
        if (allPassed)
            logger.LogInformation("Audit test passed for order {OrderId}", orderId);
        else
            logger.LogWarning("Audit test failed for order {OrderId}", orderId);

        return new AuditTestReport(allPassed, steps, allEntries, orderId);
    }

    private async Task<AuditTrailEntity?> WaitForAuditAsync(
        int expectedMinCount,
        Func<AuditTrailEntity, bool> predicate,
        CancellationToken ct)
    {
        for (var attempt = 0; attempt < 50; attempt++)
        {
            var count = await db.AuditTrail.CountAsync(ct);
            if (count >= expectedMinCount)
            {
                var candidates = await db.AuditTrail
                    .AsNoTracking()
                    .OrderByDescending(a => a.ChangedAt)
                    .Take(20)
                    .ToListAsync(ct);

                var match = candidates.FirstOrDefault(predicate);
                if (match is not null)
                    return match;
            }

            await Task.Delay(100, ct);
        }

        return null;
    }

    private static AuditTestStep Assert(string name, bool passed, string? details)
        => new(name, passed, passed ? null : details);
}
