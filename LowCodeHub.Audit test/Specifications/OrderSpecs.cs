using System.Linq.Expressions;
using LowCodeHub.Audit_test.Data;
using LowCodeHub.QueryableExtensions.Specifications;
using Microsoft.EntityFrameworkCore.Query;

namespace LowCodeHub.Audit_test.Specifications;

public sealed class OrderByIdSpec(Guid id) : Criterion<Order>
{
    public override Expression<Func<Order, bool>> Criteria => o => o.Id == id;
}

public sealed class AddOrderSpec(Order order) : IAddSpecification<Order>
{
    public Order Add() => order;
}

public sealed class CancelOrderSpec : IUpdateSpecification<Order>
{
    public Action<UpdateSettersBuilder<Order>> Update()
        => s => s.SetProperty(o => o.Status, "Cancelled");
}

public sealed class IncreaseTotalSpec(decimal amount) : IUpdateSpecification<Order>
{
    public Action<UpdateSettersBuilder<Order>> Update()
        => s => s.SetProperty(o => o.Total, o => o.Total + amount);
}
