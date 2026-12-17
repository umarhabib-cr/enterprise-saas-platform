using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EnterpriseSaaS.Api.Data;
using EnterpriseSaaS.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseSaaS.Api.Services;

public sealed record BillingPlanResponse(string Key, string Name, string Description, string PriceLabel, int MaxMembers, int MaxWorkspaces, long StorageBytes);
public sealed record BillingOverviewResponse(string PlanKey, string Status, string? StripeCustomerId, DateTimeOffset? CurrentPeriodEnd, bool CancelAtPeriodEnd);

public sealed class StripeBillingService(
    HttpClient http,
    AppDbContext db,
    IConfiguration configuration,
    ILogger<StripeBillingService> logger)
{
    private const string StripeBase = "https://api.stripe.com/v1/";

    public static IReadOnlyList<BillingPlanResponse> Plans { get; } =
    [
        new("free", "Free", "For trying the platform", "$0", 3, 3, 100L * 1024 * 1024),
        new("starter", "Starter", "For small teams", "Paid plan", 20, 20, 5L * 1024 * 1024 * 1024),
        new("pro", "Professional", "For growing organizations", "Paid plan", 500, 1000, 100L * 1024 * 1024 * 1024)
    ];

    public async Task<BillingOverviewResponse> GetOverviewAsync(Guid tenantId, CancellationToken ct)
    {
        var subscription = await db.Subscriptions.AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == tenantId, ct);
        if (subscription is null)
            return new BillingOverviewResponse("free", "active", null, null, false);
        var effectivePlan = subscription.Status is "active" or "trialing" ? subscription.PlanKey : "free";
        return new BillingOverviewResponse(effectivePlan, subscription.Status, subscription.StripeCustomerId, subscription.CurrentPeriodEnd, subscription.CancelAtPeriodEnd);
    }

    public async Task<string> CreateCheckoutAsync(Guid tenantId, string email, string planKey, CancellationToken ct)
    {
        var plan = Plans.SingleOrDefault(x => x.Key == planKey);
        if (plan is null || plan.Key == "free") throw new InvalidOperationException("Choose a valid paid plan.");
        var priceId = configuration["STRIPE_PRICE_" + plan.Key.ToUpperInvariant()];
        if (string.IsNullOrWhiteSpace(priceId)) throw new InvalidOperationException($"Stripe price is not configured for the {plan.Name} plan.");
        var secret = configuration["STRIPE_SECRET_KEY"];
        if (string.IsNullOrWhiteSpace(secret)) throw new InvalidOperationException("Stripe billing is not configured. Set STRIPE_SECRET_KEY and the plan price IDs.");

        var subscription = await db.Subscriptions.SingleOrDefaultAsync(x => x.TenantId == tenantId, ct);
        var webBaseUrl = (configuration["PUBLIC_WEB_URL"] ?? "http://localhost:5173").TrimEnd('/');
        var successUrl = configuration["BILLING_SUCCESS_URL"];
        var cancelUrl = configuration["BILLING_CANCEL_URL"];
        var form = new Dictionary<string, string>
        {
            ["mode"] = "subscription",
            ["line_items[0][price]"] = priceId,
            ["line_items[0][quantity]"] = "1",
            ["success_url"] = string.IsNullOrWhiteSpace(successUrl) ? webBaseUrl + "/?billing=success" : successUrl,
            ["cancel_url"] = string.IsNullOrWhiteSpace(cancelUrl) ? webBaseUrl + "/?billing=cancelled" : cancelUrl,
            ["client_reference_id"] = tenantId.ToString(),
            ["metadata[tenant_id]"] = tenantId.ToString(),
            ["metadata[plan_key]"] = plan.Key,
            ["subscription_data[metadata][tenant_id]"] = tenantId.ToString(),
            ["subscription_data[metadata][plan_key]"] = plan.Key
        };
        if (!string.IsNullOrWhiteSpace(subscription?.StripeCustomerId))
            form["customer"] = subscription.StripeCustomerId;
        else
            form["customer_email"] = email;

        using var request = new HttpRequestMessage(HttpMethod.Post, StripeBase + "checkout/sessions")
        {
            Content = new FormUrlEncodedContent(form)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secret);
        using var response = await http.SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
        {
            logger.LogError("Stripe checkout request failed with {StatusCode}", (int)response.StatusCode);
            throw new InvalidOperationException("The payment provider could not create a checkout session.");
        }
        using var json = JsonDocument.Parse(body);
        if (!json.RootElement.TryGetProperty("url", out var url) || string.IsNullOrWhiteSpace(url.GetString()))
            throw new InvalidOperationException("The payment provider returned no checkout URL.");
        return url.GetString()!;
    }

    public async Task<string> CreatePortalAsync(Guid tenantId, CancellationToken ct)
    {
        var secret = configuration["STRIPE_SECRET_KEY"];
        if (string.IsNullOrWhiteSpace(secret)) throw new InvalidOperationException("Stripe billing is not configured.");
        var subscription = await db.Subscriptions.SingleOrDefaultAsync(x => x.TenantId == tenantId, ct);
        if (string.IsNullOrWhiteSpace(subscription?.StripeCustomerId))
            throw new InvalidOperationException("This organization does not have a billing customer yet.");
        using var request = new HttpRequestMessage(HttpMethod.Post, StripeBase + "billing_portal/sessions")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["customer"] = subscription.StripeCustomerId,
                ["return_url"] = configuration["PUBLIC_WEB_URL"] ?? "http://localhost:5173"
            })
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secret);
        using var response = await http.SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
        {
            logger.LogError("Stripe billing portal request failed with {StatusCode}", (int)response.StatusCode);
            throw new InvalidOperationException("The payment provider could not open the billing portal.");
        }
        using var json = JsonDocument.Parse(body);
        return json.RootElement.GetProperty("url").GetString()
            ?? throw new InvalidOperationException("The payment provider returned no portal URL.");
    }

    public async Task<bool> HandleWebhookAsync(string payload, string? signatureHeader, CancellationToken ct)
    {
        var webhookSecret = configuration["STRIPE_WEBHOOK_SECRET"];
        if (string.IsNullOrWhiteSpace(webhookSecret))
            throw new InvalidOperationException("Stripe webhook secret is not configured.");
        if (!VerifySignature(payload, signatureHeader, webhookSecret, TimeSpan.FromMinutes(5)))
            return false;

        using var document = JsonDocument.Parse(payload);
        var root = document.RootElement;
        var eventId = root.GetProperty("id").GetString();
        var eventType = root.GetProperty("type").GetString();
        if (string.IsNullOrWhiteSpace(eventId) || string.IsNullOrWhiteSpace(eventType)) return false;
        if (await db.StripeEventReceipts.AnyAsync(x => x.EventId == eventId, ct)) return true;

        var data = root.GetProperty("data").GetProperty("object");
        var metadata = data.TryGetProperty("metadata", out var metadataElement) ? metadataElement : default;
        var tenantText = ReadString(metadata, "tenant_id");
        Guid? tenantId = Guid.TryParse(tenantText, out var parsedTenant) ? parsedTenant : null;
        var stripeSubscriptionId = ReadString(data, "subscription") ?? ReadString(data, "id");
        var stripeCustomerId = ReadString(data, "customer");
        var planKey = ReadString(metadata, "plan_key");
        var status = eventType == "checkout.session.completed" ? null : ReadString(data, "status");

        if (eventType is "checkout.session.completed" or "customer.subscription.created" or "customer.subscription.updated" or "customer.subscription.deleted" or "invoice.payment_succeeded" or "invoice.payment_failed")
        {
            var subscription = tenantId is not null
                ? await db.Subscriptions.SingleOrDefaultAsync(x => x.TenantId == tenantId, ct)
                : await db.Subscriptions.SingleOrDefaultAsync(x => x.StripeSubscriptionId == stripeSubscriptionId, ct);

            if (subscription is null && tenantId is not null)
            {
                subscription = new Subscription { TenantId = tenantId.Value };
                db.Subscriptions.Add(subscription);
            }

            if (subscription is not null)
            {
                if (eventType == "customer.subscription.deleted") status = "canceled";
                if (eventType == "invoice.payment_failed" && subscription.Status != "canceled") status = "past_due";
                if (eventType == "invoice.payment_succeeded" && subscription.Status != "canceled") status = "active";
                if (!string.IsNullOrWhiteSpace(planKey) &&
                    (subscription.Status is not ("active" or "trialing") || eventType.StartsWith("customer.subscription.", StringComparison.Ordinal)))
                    subscription.PlanKey = planKey;
                if (!string.IsNullOrWhiteSpace(status)) subscription.Status = status;
                if (!string.IsNullOrWhiteSpace(stripeCustomerId)) subscription.StripeCustomerId = stripeCustomerId;
                if (eventType.StartsWith("customer.subscription.", StringComparison.Ordinal))
                {
                    if (!string.IsNullOrWhiteSpace(stripeSubscriptionId) && stripeSubscriptionId.StartsWith("sub_", StringComparison.Ordinal))
                        subscription.StripeSubscriptionId = stripeSubscriptionId;
                    if (data.TryGetProperty("current_period_end", out var periodEnd) && periodEnd.TryGetInt64(out var unix))
                        subscription.CurrentPeriodEnd = DateTimeOffset.FromUnixTimeSeconds(unix);
                    if (data.TryGetProperty("cancel_at_period_end", out var cancel))
                        subscription.CancelAtPeriodEnd = cancel.ValueKind == JsonValueKind.True;
                }
                subscription.UpdatedAt = DateTimeOffset.UtcNow;
                if (tenantId is not null)
                    db.AuditEvents.Add(new AuditEvent { TenantId = tenantId.Value, Action = "billing." + eventType.Replace('.', '_'), EntityType = "Subscription", EntityId = subscription.Id.ToString(), Details = subscription.PlanKey + ":" + subscription.Status });
            }
        }

        db.StripeEventReceipts.Add(new StripeEventReceipt { EventId = eventId, EventType = eventType });
        await db.SaveChangesAsync(ct);
        return true;
    }

    public static bool VerifySignature(string payload, string? header, string secret, TimeSpan tolerance)
    {
        if (string.IsNullOrWhiteSpace(header)) return false;
        long timestamp = 0;
        var signatures = new List<string>();
        foreach (var part in header.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var pair = part.Split('=', 2);
            if (pair.Length != 2) continue;
            if (pair[0] == "t") long.TryParse(pair[1], NumberStyles.None, CultureInfo.InvariantCulture, out timestamp);
            if (pair[0] == "v1") signatures.Add(pair[1]);
        }
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if (timestamp == 0 || Math.Abs(now - timestamp) > tolerance.TotalSeconds || signatures.Count == 0) return false;
        var signedPayload = timestamp.ToString(CultureInfo.InvariantCulture) + "." + payload;
        var expected = Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(signedPayload))).ToLowerInvariant();
        var expectedBytes = Encoding.ASCII.GetBytes(expected);
        return signatures.Any(value =>
        {
            var candidate = Encoding.ASCII.GetBytes(value.ToLowerInvariant());
            return candidate.Length == expectedBytes.Length && CryptographicOperations.FixedTimeEquals(candidate, expectedBytes);
        });
    }

    private static string? ReadString(JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}