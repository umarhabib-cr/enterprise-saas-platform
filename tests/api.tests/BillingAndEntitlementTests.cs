using System.Security.Cryptography;
using System.Text;
using EnterpriseSaaS.Api.Data;
using EnterpriseSaaS.Api.Models;
using EnterpriseSaaS.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseSaaS.Api.Tests;

public sealed class BillingAndEntitlementTests
{
    [Fact]
    public void StripeSignature_AcceptsValidRecentSignature()
    {
        const string payload = "{\"id\":\"evt_test\",\"type\":\"invoice.paid\"}";
        const string secret = "whsec_test_secret";
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var signedPayload = timestamp + "." + payload;
        var signature = Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(signedPayload))).ToLowerInvariant();

        Assert.True(StripeBillingService.VerifySignature(payload, $"t={timestamp},v1={signature}", secret, TimeSpan.FromMinutes(5)));
    }

    [Fact]
    public void StripeSignature_RejectsTamperedPayload()
    {
        const string payload = "{\"id\":\"evt_test\",\"type\":\"invoice.paid\"}";
        const string secret = "whsec_test_secret";
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var signature = Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(timestamp + "." + payload))).ToLowerInvariant();

        Assert.False(StripeBillingService.VerifySignature(payload + " ", $"t={timestamp},v1={signature}", secret, TimeSpan.FromMinutes(5)));
    }

    [Fact]
    public void StripeSignature_RejectsExpiredTimestamp()
    {
        const string payload = "{}";
        const string secret = "whsec_test_secret";
        var timestamp = DateTimeOffset.UtcNow.AddMinutes(-10).ToUnixTimeSeconds();
        var signature = Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(timestamp + "." + payload))).ToLowerInvariant();

        Assert.False(StripeBillingService.VerifySignature(payload, $"t={timestamp},v1={signature}", secret, TimeSpan.FromMinutes(5)));
    }

    [Fact]
    public async Task FreePlan_EnforcesWorkspaceLimit()
    {
        await using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        db.Workspaces.AddRange(
            new Workspace { TenantId = tenantId, Name = "One" },
            new Workspace { TenantId = tenantId, Name = "Two" },
            new Workspace { TenantId = tenantId, Name = "Three" });
        await db.SaveChangesAsync();
        var entitlements = new EntitlementService(db);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            entitlements.EnsureCanAddWorkspaceAsync(tenantId, CancellationToken.None));

        Assert.Contains("3 workspaces", exception.Message);
    }

    [Fact]
    public async Task ActiveStarterSubscription_UsesHigherWorkspaceLimit()
    {
        await using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        db.Tenants.Add(new Tenant { Id = tenantId, Name = "Starter tenant" });
        db.Subscriptions.Add(new Subscription { TenantId = tenantId, PlanKey = "starter", Status = "active" });
        db.Workspaces.AddRange(
            new Workspace { TenantId = tenantId, Name = "One" },
            new Workspace { TenantId = tenantId, Name = "Two" },
            new Workspace { TenantId = tenantId, Name = "Three" });
        await db.SaveChangesAsync();

        await new EntitlementService(db).EnsureCanAddWorkspaceAsync(tenantId, CancellationToken.None);
    }

    [Fact]
    public async Task PastDueSubscription_FallsBackToFreeEntitlements()
    {
        await using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        db.Tenants.Add(new Tenant { Id = tenantId, Name = "Past due tenant" });
        db.Subscriptions.Add(new Subscription { TenantId = tenantId, PlanKey = "pro", Status = "past_due" });
        await db.SaveChangesAsync();

        var plan = await new EntitlementService(db).GetAsync(tenantId, CancellationToken.None);

        Assert.Equal("free", plan.PlanKey);
        Assert.Equal(3, plan.MaxWorkspaces);
    }

    private static AppDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new AppDbContext(options);
    }
}