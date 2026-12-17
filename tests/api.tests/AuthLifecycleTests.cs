using EnterpriseSaaS.Api.Data;
using EnterpriseSaaS.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace EnterpriseSaaS.Api.Tests;

public sealed class AuthLifecycleTests
{
    [Fact]
    public async Task RegistrationRequiresEmailVerificationBeforeLogin()
    {
        await using var db = CreateDb();
        var email = new FakeEmailSender();
        var service = CreateAuthService(db, email);

        var registration = await service.RegisterAsync(
            new RegisterRequest("Northwind", "Alex Morgan", " ALEX@example.com ", "a-long-password-123"),
            CancellationToken.None);

        Assert.NotNull(registration);
        Assert.True(registration.VerificationRequired);
        Assert.Null(await service.LoginAsync(new LoginRequest("alex@example.com", "a-long-password-123"), CancellationToken.None));

        var token = GetToken(email.PreviewUrl, "verify");
        Assert.True(await service.VerifyEmailAsync(token, CancellationToken.None));

        var session = await service.LoginAsync(new LoginRequest("alex@example.com", "a-long-password-123"), CancellationToken.None);
        Assert.NotNull(session);
        Assert.False(string.IsNullOrWhiteSpace(session.AccessToken));
        Assert.False(string.IsNullOrWhiteSpace(session.RefreshToken));
    }

    [Fact]
    public async Task InvitationAcceptanceCreatesVerifiedUserInInvitingTenant()
    {
        await using var db = CreateDb();
        var email = new FakeEmailSender();
        var tenant = new EnterpriseSaaS.Api.Models.Tenant { Name = "Contoso" };
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync();

        var tenantService = new TenantService(db, email, CreateConfiguration());
        var invitation = await tenantService.InviteAsync(
            tenant.Id,
            Guid.NewGuid(),
            "Owner",
            "new.member@example.com",
            "Member",
            CancellationToken.None);

        Assert.NotNull(invitation);
        var token = GetToken(email.PreviewUrl, "invite");
        var authService = CreateAuthService(db, email);
        var session = await authService.AcceptInvitationAsync(
            new InvitationAcceptanceRequest(token, "New Member", "another-long-password-123"),
            CancellationToken.None);

        Assert.NotNull(session);
        Assert.Equal(tenant.Id, session.TenantId);
        Assert.Equal("Member", session.Role);
        Assert.NotNull(await db.Users.SingleOrDefaultAsync(x => x.Email == "new.member@example.com" && x.EmailVerifiedAt != null));
    }

    [Fact]
    public async Task InvitationCannotBeAcceptedTwice()
    {
        await using var db = CreateDb();
        var email = new FakeEmailSender();
        var tenant = new EnterpriseSaaS.Api.Models.Tenant { Name = "Fabrikam" };
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync();
        var tenantService = new TenantService(db, email, CreateConfiguration());
        await tenantService.InviteAsync(tenant.Id, Guid.NewGuid(), "Owner", "once@example.com", "Member", CancellationToken.None);
        var token = GetToken(email.PreviewUrl, "invite");
        var service = CreateAuthService(db, email);
        var request = new InvitationAcceptanceRequest(token, "One Time User", "another-long-password-123");

        Assert.NotNull(await service.AcceptInvitationAsync(request, CancellationToken.None));
        Assert.Null(await service.AcceptInvitationAsync(request, CancellationToken.None));
    }

    [Fact]
    public async Task SsoLogin_RequiresAnExistingVerifiedAccount()
    {
        await using var db = CreateDb();
        var email = new FakeEmailSender();
        var service = CreateAuthService(db, email);

        Assert.Null(await service.LoginWithExternalIdentityAsync("unknown@example.com", CancellationToken.None));

        await service.RegisterAsync(
            new RegisterRequest("SSO Tenant", "Existing User", "sso.user@example.com", "secure-password-123"),
            CancellationToken.None);
        var verificationToken = GetToken(email.PreviewUrl, "verify");
        Assert.True(await service.VerifyEmailAsync(verificationToken, CancellationToken.None));

        var session = await service.LoginWithExternalIdentityAsync("SSO.USER@example.com", CancellationToken.None);

        Assert.NotNull(session);
        Assert.Equal("sso.user@example.com", session.Email);
        Assert.Equal("Owner", session.Role);
    }

    private static AuthService CreateAuthService(AppDbContext db, FakeEmailSender email) =>
        new(db, CreateConfiguration(), email, NullLogger<AuthService>.Instance);

    private static IConfiguration CreateConfiguration() =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["JWT_SIGNING_KEY"] = "local-test-signing-key-that-is-at-least-32-bytes-long",
            ["JWT_ISSUER"] = "EnterpriseSaaS",
            ["JWT_AUDIENCE"] = "EnterpriseSaaS.Web",
            ["PUBLIC_WEB_URL"] = "http://localhost:5173"
        }).Build();

    private static AppDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new AppDbContext(options);
    }

    private static string GetToken(string? previewUrl, string key)
    {
        Assert.False(string.IsNullOrWhiteSpace(previewUrl));
        var query = new Uri(previewUrl!).Query.TrimStart('?');
        var pair = query.Split('&').Single(x => x.StartsWith(key + "=", StringComparison.Ordinal));
        return Uri.UnescapeDataString(pair[(key.Length + 1)..]);
    }

    private sealed class FakeEmailSender : IEmailSender
    {
        public string? PreviewUrl { get; private set; }

        public Task SendAsync(string email, string subject, string html, string developmentPreviewUrl, CancellationToken cancellationToken)
        {
            PreviewUrl = developmentPreviewUrl;
            return Task.CompletedTask;
        }
    }
}