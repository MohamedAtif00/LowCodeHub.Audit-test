using LowCodeHub.QueryableExtensions.Abstractions;
using LowCodeHub.QueryableExtensions.Models;

namespace LowCodeHub.Audit_test.Services;

public sealed class HttpUserContextProvider(IHttpContextAccessor http) : IUserContextProvider
{
    public ValueTask<UserContext> GetAsync(CancellationToken ct = default)
    {
        var userId = http.HttpContext?.Request.Headers["X-User-Id"].FirstOrDefault()
            ?? http.HttpContext?.User?.FindFirst("sub")?.Value
            ?? "audit-test-user";

        return ValueTask.FromResult(new UserContext
        {
            UserId = userId,
            Roles = ["tester"]
        });
    }
}
