using EnterpriseSaaS.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseSaaS.Api.Services;

public sealed record DailyUsageResponse(DateOnly Date, int WorkspacesCreated, int MembersJoined, int FilesUploaded, long FileBytes);
public sealed record AnalyticsSummaryResponse(
    int Members,
    int Workspaces,
    int PendingInvitations,
    int Files,
    long StorageBytes,
    int EventsLast30Days,
    string PlanKey,
    string SubscriptionStatus,
    DateTimeOffset? CurrentPeriodEnd,
    IReadOnlyList<DailyUsageResponse> DailyUsage);

public sealed class AnalyticsService(AppDbContext db)
{
    public async Task<AnalyticsSummaryResponse> GetSummaryAsync(Guid tenantId, int days, CancellationToken ct)
    {
        var period = Math.Clamp(days, 7, 90);
        var from = DateTimeOffset.UtcNow.AddDays(-period);
        var members = await db.Users.CountAsync(x => x.TenantId == tenantId, ct);
        var workspaces = await db.Workspaces.CountAsync(x => x.TenantId == tenantId, ct);
        var pendingInvitations = await db.TenantInvitations.CountAsync(
            x => x.TenantId == tenantId && x.AcceptedAt == null && x.ExpiresAt > DateTimeOffset.UtcNow, ct);
        var fileCount = await db.StoredFiles.CountAsync(x => x.TenantId == tenantId, ct);
        var storageBytes = await db.StoredFiles.Where(x => x.TenantId == tenantId)
            .SumAsync(x => (long?)x.SizeBytes, ct) ?? 0;
        var files = await db.StoredFiles.AsNoTracking()
            .Where(x => x.TenantId == tenantId && x.CreatedAt >= from)
            .Select(x => new { x.SizeBytes, x.CreatedAt }).ToListAsync(ct);
        var workspaceDates = await db.Workspaces.AsNoTracking()
            .Where(x => x.TenantId == tenantId && x.CreatedAt >= from)
            .Select(x => x.CreatedAt).ToListAsync(ct);
        var memberDates = await db.Users.AsNoTracking()
            .Where(x => x.TenantId == tenantId && x.CreatedAt >= from)
            .Select(x => x.CreatedAt).ToListAsync(ct);
        var events = await db.AuditEvents.CountAsync(x => x.TenantId == tenantId && x.CreatedAt >= DateTimeOffset.UtcNow.AddDays(-30), ct);
        var subscription = await db.Subscriptions.AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == tenantId, ct);

        var workspaceByDay = workspaceDates
            .GroupBy(x => DateOnly.FromDateTime(x.UtcDateTime))
            .ToDictionary(g => g.Key, g => g.Count());
        var membersByDay = memberDates
            .GroupBy(x => DateOnly.FromDateTime(x.UtcDateTime))
            .ToDictionary(g => g.Key, g => g.Count());
        var filesByDay = files
            .GroupBy(x => DateOnly.FromDateTime(x.CreatedAt.UtcDateTime))
            .ToDictionary(g => g.Key, g => (Count: g.Count(), Bytes: g.Sum(x => x.SizeBytes)));

        var daily = Enumerable.Range(0, period)
            .Select(offset => DateOnly.FromDateTime(from.UtcDateTime).AddDays(offset))
            .Select(day =>
            {
                workspaceByDay.TryGetValue(day, out var workspaceCount);
                membersByDay.TryGetValue(day, out var memberCount);
                filesByDay.TryGetValue(day, out var fileStats);
                return new DailyUsageResponse(day, workspaceCount, memberCount, fileStats.Count, fileStats.Bytes);
            })
            .ToArray();

        return new AnalyticsSummaryResponse(
            members,
            workspaces,
            pendingInvitations,
            fileCount,
            storageBytes,
            events,
            subscription is not null && (subscription.Status is "active" or "trialing") ? subscription.PlanKey : "free",
            subscription?.Status ?? "active",
            subscription?.CurrentPeriodEnd,
            daily);
    }
}