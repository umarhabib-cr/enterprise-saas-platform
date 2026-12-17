using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EnterpriseSaaS.Api.Data;
using EnterpriseSaaS.Api.Models;
using EnterpriseSaaS.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace EnterpriseSaaS.Api.Tests;

public sealed class StripeWebhookTests
{
    [Fact]
    public async Task CheckoutCompletionDoesNotGrantEntitlementsUntilSubscriptionIsActive()
    {
        await using var db = CreateDb();
        var tenant = new Tenant { Name = "Webhook tenant" };
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync();

                db.Workspaces.AddRange(
            new Workspace { TenantId = tenant.Id, Name = "One" },
            new Workspace { TenantId = tenant.Id, Name = "Two" },
            new Workspace { TenantId = tenant.Id, Name = "Three" });
        await db.SaveChangesAsync();

        var service = CreateService(db);
        var checkoutPayload = JsonSerializer.Serialize(new
        {
            id = "evt_checkout",
            type = "checkout.session.completed",
            data = new
            {
                @object = new
                {
                    id = "cs_test",
                    subscription = "sub_test",
                    customer = "cus_test",
                    metadata = new { tenant_id = tenant.Id.ToString(), plan_key = "starter" }
                }
            }
        });

        Assert.True(await SendAsync(service, checkoutPayload));
        var subscription = await db.Subscriptions.SingleAsync(x => x.TenantId == tenant.Id);
        Assert.Equal("incomplete", subscription.Status);
        Assert.Equal("starter", subscription.PlanKey);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new EntitlementService(db).EnsureCanAddWorkspaceAsync(tenant.Id, CancellationToken.None));

        var subscriptionPayload = JsonSerializer.Serialize(new
        {
            id = "evt_subscription",
            type = "customer.subscription.created",
            data = new
            {
                @object = new
                {
                    id = "sub_test",
                    customer = "cus_test",
                    status = "active",
                    current_period_end = DateTimeOffset.UtcNow.AddDays(30).ToUnixTimeSeconds(),
                    cancel_at_period_end = false,
                    metadata = new { tenant_id = tenant.Id.ToString(), plan_key = "starter" }
                }
            }
        });

        Assert.True(await SendAsync(service, subscriptionPayload));
        Assert.Equal("active", (await db.Subscriptions.SingleAsync(x => x.TenantId == tenant.Id)).Status);
        await new EntitlementService(db).EnsureCanAddWorkspaceAsync(tenant.Id, CancellationToken.None);
        Assert.Equal(2, await db.StripeEventReceipts.CountAsync());

        var lateCheckout = checkoutPayload
            .Replace("evt_checkout", "evt_checkout_late", StringComparison.Ordinal)
            .Replace("\"plan_key\":\"starter\"", "\"plan_key\":\"pro\"", StringComparison.Ordinal);
        Assert.True(await SendAsync(service, lateCheckout));
        var activeAfterLateCheckout = await db.Subscriptions.SingleAsync(x => x.TenantId == tenant.Id);
        Assert.Equal("active", activeAfterLateCheckout.Status);
        Assert.Equal("starter", activeAfterLateCheckout.PlanKey);

        var deletedPayload = JsonSerializer.Serialize(new
        {
            id = "evt_subscription_deleted",
            type = "customer.subscription.deleted",
            data = new
            {
                @object = new
                {
                    id = "sub_test",
                    customer = "cus_test",
                    status = "canceled",
                    metadata = new { tenant_id = tenant.Id.ToString(), plan_key = "starter" }
                }
            }
        });
        Assert.True(await SendAsync(service, deletedPayload));

        var latePaidInvoice = JsonSerializer.Serialize(new
        {
            id = "evt_invoice_paid_after_cancel",
            type = "invoice.payment_succeeded",
            data = new
            {
                @object = new
                {
                    id = "in_test",
                    subscription = "sub_test",
                    customer = "cus_test",
                    metadata = new { tenant_id = tenant.Id.ToString(), plan_key = "starter" }
                }
            }
        });
        Assert.True(await SendAsync(service, latePaidInvoice));
        Assert.Equal("canceled", (await db.Subscriptions.SingleAsync(x => x.TenantId == tenant.Id)).Status);
    }

    [Fact]
    public async Task DuplicateWebhookEvent_IsAcknowledgedWithoutDuplicateReceipt()
    {
        await using var db = CreateDb();
        var tenant = new Tenant { Name = "Idempotent tenant" };
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync();
        var service = CreateService(db);
        var payload = JsonSerializer.Serialize(new
        {
            id = "evt_checkout_duplicate",
            type = "checkout.session.completed",
            data = new
            {
                @object = new
                {
                    id = "cs_duplicate",
                    subscription = "sub_duplicate",
                    customer = "cus_duplicate",
                    metadata = new { tenant_id = tenant.Id.ToString(), plan_key = "starter" }
                }
            }
        });

        Assert.True(await SendAsync(service, payload));
        Assert.True(await SendAsync(service, payload));
        Assert.Equal(1, await db.StripeEventReceipts.CountAsync());
    }

    [Fact]
    public async Task InvalidSignatureIsRejectedWithoutPersistingEvent()
    {
        await using var db = CreateDb();
        var tenant = new Tenant { Name = "Signature tenant" };
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync();
        var service = CreateService(db);
        var payload = "{}";

        Assert.False(await service.HandleWebhookAsync(payload, "t=1,v1=invalid", CancellationToken.None));
        Assert.Empty(await db.StripeEventReceipts.ToListAsync());
    }

    private static async Task<bool> SendAsync(StripeBillingService service, string payload)
    {
        const string secret = "whsec_unit_test_secret";
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var signature = Convert.ToHexString(HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(secret),
            Encoding.UTF8.GetBytes(timestamp + "." + payload))).ToLowerInvariant();
        return await service.HandleWebhookAsync(payload, $"t={timestamp},v1={signature}", CancellationToken.None);
    }

    private static StripeBillingService CreateService(AppDbContext db)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["STRIPE_WEBHOOK_SECRET"] = "whsec_unit_test_secret"
            }).Build();
        return new StripeBillingService(new HttpClient(), db, config, NullLogger<StripeBillingService>.Instance);
    }

    private static AppDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new AppDbContext(options);
    }
}