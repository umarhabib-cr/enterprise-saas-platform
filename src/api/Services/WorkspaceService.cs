using EnterpriseSaaS.Api.Data;
using EnterpriseSaaS.Api.Models;
using EnterpriseSaaS.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseSaaS.Api.Services;

public interface IWorkspaceService
{
    Task<IReadOnlyList<WorkspaceResponse>> GetWorkspacesAsync(CancellationToken cancellationToken);
    Task<WorkspaceResponse?> GetWorkspaceAsync(Guid id, CancellationToken cancellationToken);
    Task<WorkspaceResponse> CreateWorkspaceAsync(string name, CancellationToken cancellationToken);
    Task<WorkspaceResponse?> UpdateWorkspaceAsync(Guid id, string name, CancellationToken cancellationToken);
    Task<bool> DeleteWorkspaceAsync(Guid id, CancellationToken cancellationToken);
}

public sealed class WorkspaceService(AppDbContext db, ITenantContext tenant) : IWorkspaceService
{
    public async Task<IReadOnlyList<WorkspaceResponse>> GetWorkspacesAsync(CancellationToken cancellationToken)
    {
        if (tenant.TenantId == Guid.Empty) return [];
        return await db.Workspaces.AsNoTracking()
            .Where(x => x.TenantId == tenant.TenantId)
            .OrderBy(x => x.Name)
            .Select(x => new WorkspaceResponse(x.Id, x.Name, x.CreatedAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<WorkspaceResponse?> GetWorkspaceAsync(Guid id, CancellationToken cancellationToken)
    {
        return await db.Workspaces.AsNoTracking()
            .Where(x => x.TenantId == tenant.TenantId && x.Id == id)
            .Select(x => new WorkspaceResponse(x.Id, x.Name, x.CreatedAt))
            .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<WorkspaceResponse> CreateWorkspaceAsync(string name, CancellationToken cancellationToken)
    {
        if (tenant.TenantId == Guid.Empty) throw new InvalidOperationException("A valid tenant context is required.");
        var entity = new Workspace { TenantId = tenant.TenantId, Name = name };
        db.Workspaces.Add(entity);
        db.AuditEvents.Add(new AuditEvent { TenantId = tenant.TenantId, UserId = tenant.UserId, Action = "workspace.created", EntityType = "Workspace", EntityId = entity.Id.ToString() });
        await db.SaveChangesAsync(cancellationToken);
        return new WorkspaceResponse(entity.Id, entity.Name, entity.CreatedAt);
    }

    public async Task<WorkspaceResponse?> UpdateWorkspaceAsync(Guid id, string name, CancellationToken cancellationToken)
    {
        var entity = await db.Workspaces.SingleOrDefaultAsync(x => x.TenantId == tenant.TenantId && x.Id == id, cancellationToken);
        if (entity is null) return null;
        entity.Name = name;
        db.AuditEvents.Add(new AuditEvent { TenantId = tenant.TenantId, UserId = tenant.UserId, Action = "workspace.updated", EntityType = "Workspace", EntityId = entity.Id.ToString() });
        await db.SaveChangesAsync(cancellationToken);
        return new WorkspaceResponse(entity.Id, entity.Name, entity.CreatedAt);
    }

    public async Task<bool> DeleteWorkspaceAsync(Guid id, CancellationToken cancellationToken)
    {
        var entity = await db.Workspaces.SingleOrDefaultAsync(x => x.TenantId == tenant.TenantId && x.Id == id, cancellationToken);
        if (entity is null) return false;
        db.Workspaces.Remove(entity);
        db.AuditEvents.Add(new AuditEvent { TenantId = tenant.TenantId, UserId = tenant.UserId, Action = "workspace.deleted", EntityType = "Workspace", EntityId = entity.Id.ToString() });
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }
}

public sealed record WorkspaceResponse(Guid Id, string Name, DateTimeOffset CreatedAt);