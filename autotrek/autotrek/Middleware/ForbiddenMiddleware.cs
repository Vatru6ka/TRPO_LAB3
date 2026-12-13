using autotrek.Data;
using autotrek.Models;
using Microsoft.EntityFrameworkCore;

namespace autotrek.Middleware;

public class ForbiddenMiddleware
{
    private readonly RequestDelegate _next;

    private static readonly HashSet<string> GuestOnlyPaths = new(StringComparer.OrdinalIgnoreCase)
    {
        "/api/v1/auth/register",
        "/api/v1/auth/confirm-email",
        "/api/v1/auth/login",
        "/api/v1/auth/password-reset"
    };

    public ForbiddenMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context, AppDbContext db)
    {
        var path = context.Request.Path.Value ?? string.Empty;

        if (GuestOnlyPaths.Contains(path) &&
            context.Request.Headers.TryGetValue("X-User-Id", out var rawId) &&
            Guid.TryParse(rawId.FirstOrDefault(), out var userId))
        {
            var acc = await db.Accounts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == userId);
            if (acc is not null && acc.IsLoggedIn)
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await context.Response.WriteAsJsonAsync(
                    new ApiErrorResponse(new ApiErrorBody("ALREADY_AUTHENTICATED", "Заголовок уже содержит вошедшую учётную запись"))
                );
                return;
            }
        }

        await _next(context);
    }
}