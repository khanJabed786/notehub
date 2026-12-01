using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using NoteHub.Core.Entities;
using NoteHub.Infrastructure.Data;
using Npgsql;

namespace NoteHub.Web.Middleware;

public sealed class VisitorTrackingMiddleware(
    RequestDelegate next,
    ILogger<VisitorTrackingMiddleware> logger)
{
    private const string CookieName = "NH_VISITOR";

    public async Task InvokeAsync(HttpContext context, NoteHubDbContext db)
    {
        if (!ShouldTrack(context))
        {
            await next(context);
            return;
        }

        if (!context.Request.Cookies.TryGetValue(CookieName, out var visitorId) ||
            string.IsNullOrWhiteSpace(visitorId))
        {
            visitorId = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
            context.Response.Cookies.Append(CookieName, visitorId, new CookieOptions
            {
                HttpOnly = true,
                IsEssential = true,
                Secure = context.Request.IsHttps,
                SameSite = SameSiteMode.Lax,
                Expires = DateTimeOffset.UtcNow.AddDays(180)
            });
        }

        await next(context);
        if (context.Response.StatusCode >= StatusCodes.Status400BadRequest)
        {
            return;
        }

        try
        {
            var visitorIdHash = Convert.ToHexString(
                SHA256.HashData(Encoding.UTF8.GetBytes(visitorId))).ToLowerInvariant();
            var path = context.Request.Path.Value ?? "/";
            if (path.Length > 500)
            {
                path = path[..500];
            }

            db.VisitorVisits.Add(new VisitorVisit
            {
                Id = Guid.NewGuid(),
                VisitorIdHash = visitorIdHash,
                Path = path,
                VisitedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync(context.RequestAborted);
        }
        catch (DbUpdateException exception)
        {
            logger.LogError(exception, "Could not persist visitor tracking for {Path}", context.Request.Path);
        }
        catch (NpgsqlException exception)
        {
            logger.LogError(exception, "Could not persist visitor tracking for {Path}", context.Request.Path);
        }
    }

    private static bool ShouldTrack(HttpContext context)
    {
        var request = context.Request;
        var path = request.Path.Value ?? "/";
        return HttpMethods.IsGet(request.Method)
            && context.Response.StatusCode < StatusCodes.Status400BadRequest
            && !path.StartsWith("/Admin", StringComparison.OrdinalIgnoreCase)
            && !path.StartsWith("/reader/file/", StringComparison.OrdinalIgnoreCase)
            && !path.Equals("/payment/webhook", StringComparison.OrdinalIgnoreCase)
            && !Path.HasExtension(path)
            && !path.StartsWith("/health", StringComparison.OrdinalIgnoreCase);
    }
}
