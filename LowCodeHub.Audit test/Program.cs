using LowCodeHub.Audit_test.Data;
using LowCodeHub.Audit_test.Services;
using LowCodeHub.QueryableExtensions.Abstractions;
using LowCodeHub.QueryableExtensions.Extensions;
using Microsoft.EntityFrameworkCore;

namespace LowCodeHub.Audit_test;

public class Program
{
    public static async Task Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);

        var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
            ?? "Server=(localdb)\\mssqllocaldb;Database=LowCodeHubAuditTest;Trusted_Connection=True;TrustServerCertificate=True";

        builder.Services.AddHttpContextAccessor();
        builder.Services.AddDbContext<AppDbContext>(options =>
            options.UseSqlServer(connectionString));

        builder.Services.AddAuditedQueryableRepositories<AppDbContext, HttpUserContextProvider>(
            audit => audit.UseSqlServer(connectionString));



        builder.Services.AddScoped<IAuditEnricher, TenantAuditEnricher>();
        builder.Services.AddScoped<AuditTestRunner>();

        builder.Services.AddAuthorization();
        builder.Services.AddOpenApi();

        var app = builder.Build();


        if (app.Environment.IsDevelopment())
        {
            app.MapOpenApi();
        }
        await app.Services.EnsureAuditTrailDatabaseCreatedAsync();

        app.UseHttpsRedirection();
        app.UseAuthorization();

        app.MapGet("/", () => Results.Ok(new
        {
            message = "LowCodeHub.QueryableExtensions auditing test API",
            endpoints = new[]
            {
                "GET  /api/audit-test/run   — run full insert/update/delete audit verification",
                "GET  /api/audit-trail      — list recent audit trail rows",
                "POST /api/orders           — create an order (audited insert)",
                "PUT  /api/orders/{id}      — cancel an order (audited set-based update)",
                "DELETE /api/orders/{id}    — delete an order (audited set-based delete)"
            }
        }));

        app.MapGet("/api/audit-test/run", async (AuditTestRunner runner, CancellationToken ct) =>
        {
            var report = await runner.RunAsync(ct);
            return report.AllPassed ? Results.Ok(report) : Results.Json(report, statusCode: 500);
        });

        app.MapGet("/api/audit-trail", async (AppDbContext db, int take = 20, CancellationToken ct = default) =>
        {
            var rows = await db.AuditTrail
                .AsNoTracking()
                .OrderByDescending(a => a.ChangedAt)
                .Take(Math.Clamp(take, 1, 100))
                .ToListAsync(ct);

            return Results.Ok(rows);
        });

        app.MapPost("/api/orders", async (
            CreateOrderRequest request,
            LowCodeHub.QueryableExtensions.Abstractions.IAuditedRepository<Order> orders,
            CancellationToken ct) =>
        {
            var order = new Order
            {
                Id = Guid.NewGuid(),
                CustomerName = request.CustomerName,
                Status = "Open",
                Total = request.Total,
                InternalNotes = request.InternalNotes
            };

            orders.Add(new Specifications.AddOrderSpec(order));
            await orders.SaveChangesAsync(ct);

            return Results.Created($"/api/orders/{order.Id}", order);
        });

        app.MapPut("/api/orders/{id:guid}", async (
            Guid id,
            LowCodeHub.QueryableExtensions.Abstractions.IAuditedRepository<Order> orders,
            CancellationToken ct) =>
        {
            var updated = await orders.UpdateAsync(
                new Specifications.OrderByIdSpec(id),
                new Specifications.CancelOrderSpec(),
                ct);

            return updated == 0 ? Results.NotFound() : Results.NoContent();
        });

        app.MapDelete("/api/orders/{id:guid}", async (
            Guid id,
            LowCodeHub.QueryableExtensions.Abstractions.IAuditedRepository<Order> orders,
            CancellationToken ct) =>
        {
            var deleted = await orders.RemoveAsync(new Specifications.OrderByIdSpec(id), ct);
            return deleted == 0 ? Results.NotFound() : Results.NoContent();
        });

        await app.RunAsync();
    }
}

public sealed record CreateOrderRequest(string CustomerName, decimal Total, string? InternalNotes);
