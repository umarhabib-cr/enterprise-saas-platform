using EnterpriseSaaS.Api.Data;
using EnterpriseSaaS.Api.Models;
using EnterpriseSaaS.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseSaaS.Api.Tests;

public sealed class AnalyticsServiceTests
{
    [Fact]
    public async Task Summary_IsLimitedToTheRequestedTenant()
    {
        await using var db = CreateDb();
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        db.Tenants.AddRange(new Tenant { Id = tenantA, Name = "Tenant A" }, new Tenant { Id = tenantB, Name = "Tenant B" });
        db.Users.AddRange(
            new User { TenantId = tenantA, Email = "a@example.com", FullName = "Tenant A", PasswordHash = "hash", Role = "Owner" },
            new User { TenantId = tenantB, Email = "b@example.com", FullName = "Tenant B", PasswordHash = "hash", Role = "Owner" });
        db.Workspaces.Add(new Workspace { TenantId = tenantA, Name = "Tenant A workspace" });
        db.Workspaces.Add(new Workspace { TenantId = tenantB, Name = "Tenant B workspace" });
        db.StoredFiles.Add(new StoredFile { TenantId = tenantA, UploadedByUserId = Guid.NewGuid(), OriginalName = "brief.txt", StorageName = "brief.txt", ContentType = "text/plain", SizeBytes = 2048, Sha256 = new string('A', 64) });
        await db.SaveChangesAsync();

        var result = await new AnalyticsService(db).GetSummaryAsync(tenantA, 30, CancellationToken.None);

        Assert.Equal(1, result.Members);
        Assert.Equal(1, result.Workspaces);
        Assert.Equal(1, result.Files);
        Assert.Equal(2048, result.StorageBytes);
        Assert.Equal("free", result.PlanKey);
    }

    [Fact]
    public async Task Summary_ClampsRequestedWindowAndReportsPendingInvitations()
    {
        await using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        db.Tenants.Add(new Tenant { Id = tenantId, Name = "Invitation tenant" });
        db.TenantInvitations.Add(new TenantInvitation
        {
            TenantId = tenantId,
            Email = "invite@example.com",
            Role = "Member",
            TokenHash = new string('B', 64),
            ExpiresAt = DateTimeOffset.UtcNow.AddDays(2)
        });
        await db.SaveChangesAsync();

        var result = await new AnalyticsService(db).GetSummaryAsync(tenantId, 500, CancellationToken.None);

        Assert.Equal(1, result.PendingInvitations);
        Assert.Equal(90, result.DailyUsage.Count);
    }

    private static AppDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new AppDbContext(options);
    }
}