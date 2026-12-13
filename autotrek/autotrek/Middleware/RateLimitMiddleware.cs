using System.Collections.Concurrent;
using autotrek.Models;

namespace autotrek.Middleware;

public class RateLimitMiddleware
{
    private readonly RequestDelegate _next;
    private static readonly ConcurrentDictionary<string, (DateTime Start, int Count)> _counters = new();
    private const int MaxRequestsPerMinute = 30;

    public RateLimitMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context)
    {
        var ip = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        var now = DateTime.UtcNow;

        var entry = _counters.AddOrUpdate(
            ip,
            _ => (now, 1),
            (_, old) => (now - old.Start).TotalMinutes >= 1 ? (now, 1) : (old.Start, old.Count + 1)
        );

        if (entry.Count > MaxRequestsPerMinute)
        {
            context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            context.Response.Headers["Retry-After"] = "60";
            await context.Response.WriteAsJsonAsync(
                new ApiErrorResponse(new ApiErrorBody("TOO_MANY_REQUESTS", "Превышен лимит запросов. Повторите позже."))
            );
            return;
        }

        await _next(context);
    }
}