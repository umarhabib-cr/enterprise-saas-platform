using EnterpriseSaaS.Api.Data;
using EnterpriseSaaS.Api.Security;
using EnterpriseSaaS.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseSaaS.Api.Tests;

public sealed class WorkspaceServiceTests
{
    [Fact]
    public async Task GetWorkspacesAsync_ReturnsOnlyCurrentTenantWorkspaces()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        await using var db = CreateDb();
        db.Workspaces.AddRange(
            new() { TenantId = tenantA, Name = "Tenant A workspace" },
            new() { TenantId = tenantB, Name = "Tenant B workspace" });
        await db.SaveChangesAsync();

        var service = new WorkspaceService(db, new FakeTenantContext(tenantA));
        var result = await service.GetWorkspacesAsync(CancellationToken.None);

        var workspace = Assert.Single(result);
        Assert.Equal("Tenant A workspace", workspace.Name);
    }

    [Fact]
    public async Task GetWorkspacesAsync_ReturnsEmptyWhenTenantIsMissing()
    {
        await using var db = CreateDb();
        db.Workspaces.Add(new() { TenantId = Guid.NewGuid(), Name = "Private workspace" });
        await db.SaveChangesAsync();

        var service = new WorkspaceService(db, new FakeTenantContext(Guid.Empty));
        var result = await service.GetWorkspacesAsync(CancellationToken.None);

        Assert.Empty(result);
    }

    [Fact]
    public async Task CreateWorkspaceAsync_RejectsMissingTenant()
    {
        await using var db = CreateDb();
        var service = new WorkspaceService(db, new FakeTenantContext(Guid.Empty));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CreateWorkspaceAsync("Unsafe workspace", CancellationToken.None));
    }

    [Fact]
    public async Task CreateWorkspaceAsync_AssignsCurrentTenant()
    {
        var tenantId = Guid.NewGuid();
        await using var db = CreateDb();
        var service = new WorkspaceService(db, new FakeTenantContext(tenantId));

        var created = await service.CreateWorkspaceAsync("Operations", CancellationToken.None);

        var stored = await db.Workspaces.SingleAsync();
        Assert.Equal(tenantId, stored.TenantId);
        Assert.Equal(created.Id, stored.Id);
        Assert.Equal("Operations", stored.Name);
    }

    [Fact]
    public async Task GetWorkspaceAsync_DoesNotReturnAnotherTenantsWorkspace()
    {
        var tenantId = Guid.NewGuid();
        await using var db = CreateDb();
        var other = new EnterpriseSaaS.Api.Models.Workspace { TenantId = Guid.NewGuid(), Name = "Private" };
        db.Workspaces.Add(other);
        await db.SaveChangesAsync();

        var service = new WorkspaceService(db, new FakeTenantContext(tenantId));

        Assert.Null(await service.GetWorkspaceAsync(other.Id, CancellationToken.None));
    }

    [Fact]
    public async Task UpdateWorkspaceAsync_OnlyUpdatesCurrentTenantsWorkspace()
    {
        var tenantId = Guid.NewGuid();
        await using var db = CreateDb();
        var workspace = new EnterpriseSaaS.Api.Models.Workspace { TenantId = tenantId, Name = "Before" };
        db.Workspaces.Add(workspace);
        await db.SaveChangesAsync();
        var service = new WorkspaceService(db, new FakeTenantContext(tenantId));

        var updated = await service.UpdateWorkspaceAsync(workspace.Id, "After", CancellationToken.None);

        Assert.Equal("After", updated?.Name);
        Assert.Equal("After", (await db.Workspaces.SingleAsync()).Name);
    }

    [Fact]
    public async Task DeleteWorkspaceAsync_DoesNotDeleteAnotherTenantsWorkspace()
    {
        await using var db = CreateDb();
        var workspace = new EnterpriseSaaS.Api.Models.Workspace { TenantId = Guid.NewGuid(), Name = "Private" };
        db.Workspaces.Add(workspace);
        await db.SaveChangesAsync();
        var service = new WorkspaceService(db, new FakeTenantContext(Guid.NewGuid()));

        Assert.False(await service.DeleteWorkspaceAsync(workspace.Id, CancellationToken.None));
        Assert.Single(await db.Workspaces.ToListAsync());
    }

    private static AppDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new AppDbContext(options);
    }

    private sealed class FakeTenantContext(Guid tenantId) : ITenantContext
    {
        public Guid TenantId { get; } = tenantId;
        public Guid UserId { get; } = Guid.NewGuid();
        public string Role { get; } = "Owner";
    }
}