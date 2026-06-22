using LowCodeHub.QueryableExtensions.Abstractions;
using LowCodeHub.QueryableExtensions.Models;

namespace LowCodeHub.Audit_test.Services;

public sealed class TenantAuditEnricher : IAuditEnricher
{
    public ValueTask EnrichAsync(AuditEntry entry, CancellationToken ct = default)
    {
        entry.Metadata["tenant"] = "audit-test-tenant";
        return ValueTask.CompletedTask;
    }
}
