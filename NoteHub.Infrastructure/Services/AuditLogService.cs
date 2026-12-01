using NoteHub.Core.Entities;
using NoteHub.Infrastructure.Data;

namespace NoteHub.Infrastructure.Services;

public interface IAuditLogService
{
    Task WriteAsync(string action, string? actor, string? entityType, string? entityId, string? details, string ipAddress, string? adminUserId = null);
}

public sealed class AuditLogService(NoteHubDbContext db) : IAuditLogService
{
    public async Task WriteAsync(
        string action,
        string? actor,
        string? entityType,
        string? entityId,
        string? details,
        string ipAddress,
        string? adminUserId = null)
    {
        db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            AdminUserId = adminUserId,
            Actor = actor ?? "System",
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            Details = details,
            IpAddress = ipAddress,
            CreatedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
    }
}
