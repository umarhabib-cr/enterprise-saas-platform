using EnterpriseSaaS.Api.Data;
using EnterpriseSaaS.Api.Models;
using EnterpriseSaaS.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseSaaS.Api.Services;

public interface IWorkspaceService
{
    Task<IReadOnlyList<WorkspaceResponse>> GetWorkspacesAsync(CancellationToken cancellationToken);
    Task<WorkspaceResponse> CreateWorkspaceAsync(string name, CancellationToken cancellationToken);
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

    public async Task<WorkspaceResponse> CreateWorkspaceAsync(string name, CancellationToken cancellationToken)
    {
        if (tenant.TenantId == Guid.Empty) throw new InvalidOperationException("A valid tenant context is required.");
        var entity = new Workspace { TenantId = tenant.TenantId, Name = name };
        db.Workspaces.Add(entity);
        await db.SaveChangesAsync(cancellationToken);
        return new WorkspaceResponse(entity.Id, entity.Name, entity.CreatedAt);
    }
}

public sealed record WorkspaceResponse(Guid Id, string Name, DateTimeOffset CreatedAt);
