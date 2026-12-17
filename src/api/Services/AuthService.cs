using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using EnterpriseSaaS.Api.Data;
using EnterpriseSaaS.Api.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace EnterpriseSaaS.Api.Services;

public sealed record RegisterRequest(string TenantName, string FullName, string Email, string Password);
public sealed record LoginRequest(string Email, string Password);
public sealed record AuthResponse(string AccessToken, DateTimeOffset ExpiresAt, string RefreshToken, DateTimeOffset RefreshTokenExpiresAt, string Email, string FullName, string Role, Guid TenantId);
public sealed record RegistrationResponse(string Email, bool VerificationRequired);
public sealed record InvitationAcceptanceRequest(string Token, string FullName, string Password);

public sealed class AuthService(AppDbContext db, IConfiguration config, IEmailSender emailSender, ILogger<AuthService> logger)
{
    private readonly PasswordHasher<User> hasher = new();

    public async Task<RegistrationResponse?> RegisterAsync(RegisterRequest request, CancellationToken ct)
    {
        var email = NormalizeEmail(request.Email);
        if (await db.Users.AnyAsync(x => x.Email == email, ct)) return null;

        var tenant = new Tenant { Name = request.TenantName.Trim() };
        var user = new User
        {
            Tenant = tenant,
            Email = email,
            FullName = request.FullName.Trim(),
            Role = "Owner"
        };
        user.PasswordHash = hasher.HashPassword(user, request.Password);
        var rawToken = NewToken();
        user.EmailVerificationTokenHash = HashToken(rawToken);
        user.EmailVerificationTokenExpiresAt = DateTimeOffset.UtcNow.AddHours(24);

        db.Tenants.Add(tenant);
        db.Users.Add(user);
        db.AuditEvents.Add(new AuditEvent { TenantId = tenant.Id, UserId = user.Id, Action = "tenant.registered", EntityType = "Tenant", EntityId = tenant.Id.ToString() });
        await db.SaveChangesAsync(ct);
        await SendVerificationEmailAsync(user, rawToken, ct);
        return new RegistrationResponse(user.Email, true);
    }

    public async Task<bool> VerifyEmailAsync(string token, CancellationToken ct)
    {
        var user = await db.Users.SingleOrDefaultAsync(x => x.EmailVerificationTokenHash == HashToken(token), ct);
        if (user is null || user.EmailVerificationTokenExpiresAt <= DateTimeOffset.UtcNow) return false;
        user.EmailVerifiedAt = DateTimeOffset.UtcNow;
        user.EmailVerificationTokenHash = null;
        user.EmailVerificationTokenExpiresAt = null;
        db.AuditEvents.Add(new AuditEvent { TenantId = user.TenantId, UserId = user.Id, Action = "auth.email_verified", EntityType = "User", EntityId = user.Id.ToString() });
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task ResendVerificationAsync(string email, CancellationToken ct)
    {
        var normalized = NormalizeEmail(email);
        var user = await db.Users.SingleOrDefaultAsync(x => x.Email == normalized, ct);
        if (user is null || user.EmailVerifiedAt is not null) return;
        var rawToken = NewToken();
        user.EmailVerificationTokenHash = HashToken(rawToken);
        user.EmailVerificationTokenExpiresAt = DateTimeOffset.UtcNow.AddHours(24);
        await db.SaveChangesAsync(ct);
        await SendVerificationEmailAsync(user, rawToken, ct);
    }

    public async Task<AuthResponse?> LoginAsync(LoginRequest request, CancellationToken ct)
    {
        var email = NormalizeEmail(request.Email);
        var user = await db.Users.SingleOrDefaultAsync(x => x.Email == email, ct);
        if (user is null || user.EmailVerifiedAt is null) return null;
        if (hasher.VerifyHashedPassword(user, user.PasswordHash, request.Password) == PasswordVerificationResult.Failed) return null;
        user.LastLoginAt = DateTimeOffset.UtcNow;
        db.AuditEvents.Add(new AuditEvent { TenantId = user.TenantId, UserId = user.Id, Action = "auth.login", EntityType = "User", EntityId = user.Id.ToString() });
        return await CreateSessionAsync(user, ct);
    }

    public async Task<AuthResponse?> LoginWithExternalIdentityAsync(string email, CancellationToken ct)
    {
        var user = await db.Users.SingleOrDefaultAsync(x => x.Email == NormalizeEmail(email), ct);
        if (user is null || user.EmailVerifiedAt is null) return null;
        user.LastLoginAt = DateTimeOffset.UtcNow;
        db.AuditEvents.Add(new AuditEvent { TenantId = user.TenantId, UserId = user.Id, Action = "auth.sso_login", EntityType = "User", EntityId = user.Id.ToString() });
        return await CreateSessionAsync(user, ct);
    }

    public async Task<AuthResponse?> RefreshAsync(string rawToken, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(rawToken)) return null;
        var hash = HashToken(rawToken);
        var record = await db.RefreshTokens.Include(x => x.User).SingleOrDefaultAsync(x => x.TokenHash == hash, ct);
        var now = DateTimeOffset.UtcNow;
        if (record is null || record.RevokedAt is not null || record.ExpiresAt <= now) return null;

        var consumed = await db.RefreshTokens
            .Where(x => x.Id == record.Id && x.RevokedAt == null && x.ExpiresAt > now)
            .ExecuteUpdateAsync(update => update.SetProperty(x => x.RevokedAt, now), ct);
        if (consumed != 1) return null;

        var response = await CreateSessionAsync(record.User, ct);
        record.ReplacedByTokenHash = HashToken(response.RefreshToken);
        await db.SaveChangesAsync(ct);
        db.AuditEvents.Add(new AuditEvent { TenantId = record.User.TenantId, UserId = record.UserId, Action = "auth.refresh_rotated", EntityType = "RefreshToken", EntityId = record.Id.ToString() });
        await db.SaveChangesAsync(ct);
        return response;
    }

    public async Task LogoutAsync(string rawToken, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(rawToken)) return;
        var hash = HashToken(rawToken);
        await db.RefreshTokens.Where(x => x.TokenHash == hash && x.RevokedAt == null)
            .ExecuteUpdateAsync(update => update.SetProperty(x => x.RevokedAt, DateTimeOffset.UtcNow), ct);
    }

    public async Task ForgotPasswordAsync(string email, CancellationToken ct)
    {
        var user = await db.Users.SingleOrDefaultAsync(x => x.Email == NormalizeEmail(email), ct);
        if (user is null) return;
        var rawToken = NewToken();
        user.PasswordResetTokenHash = HashToken(rawToken);
        user.PasswordResetTokenExpiresAt = DateTimeOffset.UtcNow.AddHours(1);
        await db.SaveChangesAsync(ct);
        var url = BuildWebUrl("reset", rawToken);
        var html = "<p>A password reset was requested for your account.</p><p><a href=\"" + url + "\">Reset password</a></p><p>This link expires in one hour. Ignore this email if you did not request it.</p>";
        await emailSender.SendAsync(user.Email, "Reset your Enterprise SaaS password", html, url, ct);
    }

    public async Task<bool> ResetPasswordAsync(string token, string newPassword, CancellationToken ct)
    {
        var user = await db.Users.SingleOrDefaultAsync(x => x.PasswordResetTokenHash == HashToken(token), ct);
        if (user is null || user.PasswordResetTokenExpiresAt <= DateTimeOffset.UtcNow) return false;
        user.PasswordHash = hasher.HashPassword(user, newPassword);
        user.PasswordResetTokenHash = null;
        user.PasswordResetTokenExpiresAt = null;
        var now = DateTimeOffset.UtcNow;
        await db.RefreshTokens.Where(x => x.UserId == user.Id && x.RevokedAt == null)
            .ExecuteUpdateAsync(update => update.SetProperty(x => x.RevokedAt, now), ct);
        db.AuditEvents.Add(new AuditEvent { TenantId = user.TenantId, UserId = user.Id, Action = "auth.password_reset", EntityType = "User", EntityId = user.Id.ToString() });
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<Guid?> FindValidInvitationTenantIdAsync(string token, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;
        return await db.TenantInvitations.AsNoTracking()
            .Where(x => x.TokenHash == HashToken(token) && x.AcceptedAt == null && x.ExpiresAt > DateTimeOffset.UtcNow)
            .Select(x => (Guid?)x.TenantId)
            .SingleOrDefaultAsync(ct);
    }

    public async Task<AuthResponse?> AcceptInvitationAsync(InvitationAcceptanceRequest request, CancellationToken ct)
    {
        var invitation = await db.TenantInvitations.SingleOrDefaultAsync(x => x.TokenHash == HashToken(request.Token), ct);
        if (invitation is null || invitation.AcceptedAt is not null || invitation.ExpiresAt <= DateTimeOffset.UtcNow) return null;
        if (await db.Users.AnyAsync(x => x.Email == invitation.Email, ct)) return null;
        var user = new User
        {
            TenantId = invitation.TenantId,
            Email = invitation.Email,
            FullName = request.FullName.Trim(),
            Role = invitation.Role,
            EmailVerifiedAt = DateTimeOffset.UtcNow
        };
        user.PasswordHash = hasher.HashPassword(user, request.Password);
        invitation.AcceptedAt = DateTimeOffset.UtcNow;
        db.Users.Add(user);
        db.AuditEvents.Add(new AuditEvent { TenantId = user.TenantId, UserId = user.Id, Action = "tenant.invitation_accepted", EntityType = "User", EntityId = user.Id.ToString() });
        await db.SaveChangesAsync(ct);
        return await CreateSessionAsync(user, ct);
    }

    private async Task<AuthResponse> CreateSessionAsync(User user, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var accessExpires = now.AddHours(1);
        var refreshExpires = now.AddDays(30);
        var accessToken = CreateAccessToken(user, accessExpires);
        var refreshToken = NewToken();
        db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = HashToken(refreshToken),
            CreatedAt = now,
            ExpiresAt = refreshExpires
        });
        await db.SaveChangesAsync(ct);
        return new AuthResponse(accessToken, accessExpires, refreshToken, refreshExpires, user.Email, user.FullName, user.Role, user.TenantId);
    }

    private string CreateAccessToken(User user, DateTimeOffset expires)
    {
        var key = config["JWT_SIGNING_KEY"] ?? config["Jwt:SigningKey"] ?? throw new InvalidOperationException("JWT signing key is not configured.");
        var issuer = config["JWT_ISSUER"] ?? "EnterpriseSaaS";
        var audience = config["JWT_AUDIENCE"] ?? "EnterpriseSaaS.Web";
        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new Claim(JwtRegisteredClaimNames.Email, user.Email),
            new Claim(ClaimTypes.Name, user.FullName),
            new Claim(ClaimTypes.Role, user.Role),
            new Claim("tenant_id", user.TenantId.ToString())
        };
        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),
            SecurityAlgorithms.HmacSha256);
        var jwt = new JwtSecurityToken(issuer, audience, claims, expires: expires.UtcDateTime, signingCredentials: credentials);
        return new JwtSecurityTokenHandler().WriteToken(jwt);
    }

    private async Task SendVerificationEmailAsync(User user, string rawToken, CancellationToken ct)
    {
        var url = BuildWebUrl("verify", rawToken);
        var html = "<p>Welcome to Enterprise SaaS.</p><p><a href=\"" + url + "\">Verify your email address</a></p><p>This link expires in 24 hours.</p>";
        try
        {
            await emailSender.SendAsync(user.Email, "Verify your Enterprise SaaS email", html, url, ct);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Could not send verification email to {Email}. The user can request another verification email.", user.Email);
        }
    }

    private string BuildWebUrl(string action, string token)
    {
        var baseUrl = (config["PUBLIC_WEB_URL"] ?? "http://localhost:5173").TrimEnd('/');
        return baseUrl + "/?" + action + "=" + Uri.EscapeDataString(token);
    }

    internal static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();
    internal static string NewToken() => WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(48));
    internal static string HashToken(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}