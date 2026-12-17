using EnterpriseSaaS.Api.Data;
using EnterpriseSaaS.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseSaaS.Api.Services;

public sealed record TenantResponse(Guid Id, string Name, DateTimeOffset CreatedAt);
public sealed record TenantMemberResponse(Guid Id, string Email, string FullName, string Role, DateTimeOffset CreatedAt, DateTimeOffset? LastLoginAt);
public sealed record AuditEventResponse(Guid Id, Guid? UserId, string Action, string EntityType, string? EntityId, string? Details, DateTimeOffset CreatedAt);
public sealed record InvitationResponse(string Email, string Role, DateTimeOffset ExpiresAt);

public sealed class TenantService(AppDbContext db, IEmailSender emailSender, IConfiguration configuration)
{
    public async Task<TenantResponse?> GetTenantAsync(Guid tenantId, CancellationToken ct)
    {
        return await db.Tenants.AsNoTracking()
            .Where(x => x.Id == tenantId)
            .Select(x => new TenantResponse(x.Id, x.Name, x.CreatedAt))
            .SingleOrDefaultAsync(ct);
    }

    public async Task<IReadOnlyList<TenantMemberResponse>> GetMembersAsync(Guid tenantId, CancellationToken ct)
    {
        return await db.Users.AsNoTracking()
            .Where(x => x.TenantId == tenantId)
            .OrderBy(x => x.CreatedAt)
            .Select(x => new TenantMemberResponse(x.Id, x.Email, x.FullName, x.Role, x.CreatedAt, x.LastLoginAt))
            .ToListAsync(ct);
    }

    public async Task<InvitationResponse?> InviteAsync(Guid tenantId, Guid actorId, string actorRole, string email, string role, CancellationToken ct)
    {
        var normalizedEmail = AuthService.NormalizeEmail(email);
        if (role is not ("Admin" or "Member")) return null;
        if (role == "Admin" && actorRole != "Owner") return null;
        if (await db.Users.AnyAsync(x => x.Email == normalizedEmail, ct)) return null;

        var now = DateTimeOffset.UtcNow;
        var token = AuthService.NewToken();
        var invitation = new TenantInvitation
        {
            TenantId = tenantId,
            Email = normalizedEmail,
            Role = role,
            TokenHash = AuthService.HashToken(token),
            CreatedAt = now,
            ExpiresAt = now.AddDays(7)
        };
        db.TenantInvitations.Add(invitation);
        db.AuditEvents.Add(new AuditEvent { TenantId = tenantId, UserId = actorId, Action = "tenant.member_invited", EntityType = "Invitation", EntityId = invitation.Id.ToString(), Details = normalizedEmail + " (" + role + ")" });
        await db.SaveChangesAsync(ct);

        var baseUrl = (configuration["PUBLIC_WEB_URL"] ?? "http://localhost:5173").TrimEnd('/');
        var url = baseUrl + "/?invite=" + Uri.EscapeDataString(token);
        var html = "<p>You have been invited to join an Enterprise SaaS organization.</p><p><a href=\"" + url + "\">Accept invitation</a></p><p>This invitation expires in seven days.</p>";
        await emailSender.SendAsync(normalizedEmail, "You have been invited to Enterprise SaaS", html, url, ct);
        return new InvitationResponse(normalizedEmail, role, invitation.ExpiresAt);
    }

    public async Task<bool> UpdateMemberRoleAsync(Guid tenantId, Guid actorId, Guid memberId, string role, CancellationToken ct)
    {
        if (role is not ("Admin" or "Member") || memberId == actorId) return false;
        var member = await db.Users.SingleOrDefaultAsync(x => x.Id == memberId && x.TenantId == tenantId, ct);
        if (member is null || member.Role == "Owner") return false;
        var previousRole = member.Role;
        member.Role = role;
        db.AuditEvents.Add(new AuditEvent { TenantId = tenantId, UserId = actorId, Action = "tenant.member_role_changed", EntityType = "User", EntityId = member.Id.ToString(), Details = previousRole + " -> " + role });
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<bool> RemoveMemberAsync(Guid tenantId, Guid actorId, Guid memberId, CancellationToken ct)
    {
        if (memberId == actorId) return false;
        var member = await db.Users.SingleOrDefaultAsync(x => x.Id == memberId && x.TenantId == tenantId, ct);
        if (member is null || member.Role == "Owner") return false;
        db.AuditEvents.Add(new AuditEvent { TenantId = tenantId, UserId = actorId, Action = "tenant.member_removed", EntityType = "User", EntityId = member.Id.ToString(), Details = member.Email });
        db.Users.Remove(member);
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<IReadOnlyList<AuditEventResponse>> GetAuditEventsAsync(Guid tenantId, int take, CancellationToken ct)
    {
        var limit = Math.Clamp(take, 1, 100);
        return await db.AuditEvents.AsNoTracking()
            .Where(x => x.TenantId == tenantId)
            .OrderByDescending(x => x.CreatedAt)
            .Take(limit)
            .Select(x => new AuditEventResponse(x.Id, x.UserId, x.Action, x.EntityType, x.EntityId, x.Details, x.CreatedAt))
            .ToListAsync(ct);
    }

    public async Task<bool> UpdateTenantNameAsync(Guid tenantId, Guid actorId, string name, CancellationToken ct)
    {
        var tenant = await db.Tenants.SingleOrDefaultAsync(x => x.Id == tenantId, ct);
        if (tenant is null) return false;
        tenant.Name = name.Trim();
        db.AuditEvents.Add(new AuditEvent { TenantId = tenantId, UserId = actorId, Action = "tenant.updated", EntityType = "Tenant", EntityId = tenantId.ToString(), Details = "Organization name changed." });
        await db.SaveChangesAsync(ct);
        return true;
    }
}