using LowCodeHub.QueryableExtensions.Entities;

namespace LowCodeHub.Audit_test.Data;

public sealed class Order : BaseEntity<Guid>
{
    public string CustomerName { get; set; } = string.Empty;
    public string Status { get; set; } = "Open";
    public decimal Total { get; set; }
    public string? InternalNotes { get; set; }
}
