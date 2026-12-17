using EnterpriseSaaS.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseSaaS.Api.Services;

public sealed record PlanEntitlements(string PlanKey, int MaxMembers, int MaxWorkspaces, long StorageBytes);

public sealed class EntitlementService(AppDbContext db)
{
    public async Task<PlanEntitlements> GetAsync(Guid tenantId, CancellationToken ct)
    {
        var subscription = await db.Subscriptions.AsNoTracking().Where(x => x.TenantId == tenantId)
            .Select(x => new { x.PlanKey, x.Status }).SingleOrDefaultAsync(ct);
        var planKey = subscription is not null && (subscription.Status is "active" or "trialing") ? subscription.PlanKey : "free";
        var plan = StripeBillingService.Plans.SingleOrDefault(x => x.Key == planKey)
            ?? StripeBillingService.Plans[0];
        return new PlanEntitlements(plan.Key, plan.MaxMembers, plan.MaxWorkspaces, plan.StorageBytes);
    }

    public async Task EnsureCanAddWorkspaceAsync(Guid tenantId, CancellationToken ct)
    {
        var plan = await GetAsync(tenantId, ct);
        var count = await db.Workspaces.CountAsync(x => x.TenantId == tenantId, ct);
        if (count >= plan.MaxWorkspaces)
            throw new InvalidOperationException($"Your {plan.PlanKey} plan allows up to {plan.MaxWorkspaces} workspaces. Upgrade your plan to add more.");
    }

    public async Task EnsureCanAddMemberAsync(Guid tenantId, CancellationToken ct)
    {
        var plan = await GetAsync(tenantId, ct);
        var users = await db.Users.CountAsync(x => x.TenantId == tenantId, ct);
        var pending = await db.TenantInvitations.CountAsync(x => x.TenantId == tenantId && x.AcceptedAt == null && x.ExpiresAt > DateTimeOffset.UtcNow, ct);
        var count = users + pending;
        if (count >= plan.MaxMembers)
            throw new InvalidOperationException($"Your {plan.PlanKey} plan allows up to {plan.MaxMembers} members. Upgrade your plan to invite more.");
    }

    public async Task EnsureCanAcceptInvitationAsync(Guid tenantId, CancellationToken ct)
    {
        var plan = await GetAsync(tenantId, ct);
        var currentMembers = await db.Users.CountAsync(x => x.TenantId == tenantId, ct);
        if (currentMembers >= plan.MaxMembers)
            throw new InvalidOperationException($"Your {plan.PlanKey} plan allows up to {plan.MaxMembers} members. Upgrade your plan before accepting this invitation.");
    }

    public async Task EnsureCanUploadAsync(Guid tenantId, long uploadBytes, CancellationToken ct)
    {
        var plan = await GetAsync(tenantId, ct);
        var used = await db.StoredFiles.Where(x => x.TenantId == tenantId).SumAsync(x => (long?)x.SizeBytes, ct) ?? 0;
        if (used + uploadBytes > plan.StorageBytes)
            throw new InvalidOperationException($"Your {plan.PlanKey} plan storage limit has been reached. Upgrade your plan or remove files.");
    }
}