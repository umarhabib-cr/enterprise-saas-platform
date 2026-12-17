using System.Text;
using System.Security.Claims;
using System.Text.Json;
using EnterpriseSaaS.Api.Data;
using EnterpriseSaaS.Api.Security;
using EnterpriseSaaS.Api.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 12 * 1024 * 1024);
builder.Services.Configure<FormOptions>(options => options.MultipartBodyLengthLimit = 11 * 1024 * 1024);
if (!builder.Environment.IsDevelopment())
{
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
        // Production API is internal-only and reachable through the Nginx reverse proxy.
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
    });
}
var connectionString = builder.Configuration.GetConnectionString("Database")
    ?? builder.Configuration["DATABASE_URL"]
    ?? "Host=localhost;Port=5432;Database=saas_platform;Username=saas_app;Password=local-only-change-me";
var signingKey = builder.Configuration["Jwt:SigningKey"]
    ?? builder.Configuration["JWT_SIGNING_KEY"]
    ?? (builder.Environment.IsDevelopment() ? "local-development-key-change-before-deploy-123456789" : null);
if (string.IsNullOrWhiteSpace(signingKey) || Encoding.UTF8.GetByteCount(signingKey) < 32)
    throw new InvalidOperationException("JWT signing key must contain at least 32 UTF-8 bytes.");

builder.Services.AddDbContext<AppDbContext>(options => options.UseNpgsql(connectionString)
    // The initial migration is an idempotent SQL bridge for the original EnsureCreated schema.
    // Keep EF's model-diff diagnostic visible without blocking that explicit migration.
    .ConfigureWarnings(warnings => warnings.Log(RelationalEventId.PendingModelChangesWarning)));
var dataProtectionKeysPath = builder.Configuration["DATA_PROTECTION_KEYS_PATH"];
if (!string.IsNullOrWhiteSpace(dataProtectionKeysPath))
{
    Directory.CreateDirectory(dataProtectionKeysPath);
    builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(dataProtectionKeysPath));
}

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ITenantContext, TenantContext>();
builder.Services.AddScoped<IWorkspaceService, WorkspaceService>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<TenantService>();
builder.Services.AddScoped<AnalyticsService>();
builder.Services.AddScoped<EntitlementService>();
builder.Services.AddScoped<LocalFileStorageService>();
builder.Services.AddHttpClient<StripeBillingService>();
builder.Services.AddHttpClient<IEmailSender, ResendEmailSender>();
builder.Services.AddSingleton<RedisRateLimitStore>();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options => options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidIssuer = builder.Configuration["JWT_ISSUER"] ?? "EnterpriseSaaS",
        ValidateAudience = true,
        ValidAudience = builder.Configuration["JWT_AUDIENCE"] ?? "EnterpriseSaaS.Web",
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)),
        ClockSkew = TimeSpan.FromSeconds(30)
    });

var oidcAuthority = builder.Configuration["OIDC_AUTHORITY"];
var oidcClientId = builder.Configuration["OIDC_CLIENT_ID"];
var oidcClientSecret = builder.Configuration["OIDC_CLIENT_SECRET"];
var ssoEnabled = !string.IsNullOrWhiteSpace(oidcAuthority) && !string.IsNullOrWhiteSpace(oidcClientId) && !string.IsNullOrWhiteSpace(oidcClientSecret);
if (ssoEnabled)
{
    builder.Services.AddAuthentication()
        .AddCookie("sso-cookie", options =>
        {
            options.Cookie.Name = "northstar.sso";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            options.ExpireTimeSpan = TimeSpan.FromMinutes(10);
        })
        .AddOpenIdConnect("oidc", options =>
        {
            options.Authority = oidcAuthority!;
            options.ClientId = oidcClientId!;
            options.ClientSecret = oidcClientSecret!;
            options.SignInScheme = "sso-cookie";
            options.ResponseType = "code";
            options.GetClaimsFromUserInfoEndpoint = true;
            options.SaveTokens = false;
            options.Scope.Add("email");
            options.Scope.Add("profile");
            options.ClaimActions.MapUniqueJsonKey(ClaimTypes.Email, "email");
            options.ClaimActions.MapUniqueJsonKey("email_verified", "email_verified");
            options.TokenValidationParameters.NameClaimType = "name";
        });
    builder.Services.AddAuthorization(options => options.AddPolicy("SsoCookie", policy =>
    {
        policy.AddAuthenticationSchemes("sso-cookie");
        policy.RequireAuthenticatedUser();
    }));
}

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("WorkspaceAdmin", policy => policy.RequireAuthenticatedUser().RequireRole("Owner", "Admin"));
    options.AddPolicy("TenantAdmin", policy => policy.RequireAuthenticatedUser().RequireRole("Owner", "Admin"));
    options.AddPolicy("TenantOwner", policy => policy.RequireAuthenticatedUser().RequireRole("Owner"));
});
builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
    policy.WithOrigins(builder.Configuration["WEB_ORIGIN"] ?? "http://localhost:5173")
        .AllowAnyHeader()
        .AllowAnyMethod()));
builder.Services.AddHealthChecks().AddDbContextCheck<AppDbContext>();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();
await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.MigrateAsync();
}

app.UseForwardedHeaders();
app.UseExceptionHandler(handler => handler.Run(async context =>
{
    context.Response.StatusCode = StatusCodes.Status500InternalServerError;
    context.Response.ContentType = "application/problem+json";
    await context.Response.WriteAsJsonAsync(new { title = "An unexpected error occurred.", status = 500 });
}));
app.UseCors();
app.UseMiddleware<AuthRateLimitMiddleware>();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/", () => Results.Ok(new { name = "Enterprise SaaS Platform API", version = "2.0.0" }));
app.MapGet("/api/v1/billing/plans", () => Results.Ok(StripeBillingService.Plans));
app.MapPost("/api/v1/billing/webhook", async (HttpRequest request, StripeBillingService billing, CancellationToken ct) =>
{
    using var reader = new StreamReader(request.Body);
    var payload = await reader.ReadToEndAsync(ct);
    var signature = request.Headers["Stripe-Signature"].FirstOrDefault();
    try
    {
        return await billing.HandleWebhookAsync(payload, signature, ct)
            ? Results.Ok(new { received = true })
            : Results.Unauthorized();
    }
    catch (InvalidOperationException)
    {
        return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
    }
});
app.MapHealthChecks("/health");

app.MapGet("/api/v1/analytics/summary", async (int? days, ITenantContext context, AnalyticsService analytics, CancellationToken ct) =>
    Results.Ok(await analytics.GetSummaryAsync(context.TenantId, days ?? 30, ct)))
    .RequireAuthorization("TenantAdmin");

app.MapGet("/api/v1/files", async (ITenantContext context, LocalFileStorageService files, CancellationToken ct) =>
    Results.Ok(await files.ListAsync(context.TenantId, ct)))
    .RequireAuthorization();

app.MapPost("/api/v1/files", async (HttpRequest request, ITenantContext context, EntitlementService entitlements, LocalFileStorageService files, CancellationToken ct) =>
{
    if (!request.HasFormContentType)
        return Results.BadRequest(new { message = "Upload must use multipart/form-data with a file field named 'file'." });
    var form = await request.ReadFormAsync(ct);
    var file = form.Files.GetFile("file");
    if (file is null)
        return Results.BadRequest(new { message = "Select a file to upload." });
    try
    {
        await entitlements.EnsureCanUploadAsync(context.TenantId, file.Length, ct);
        return Results.Created("/api/v1/files", await files.UploadAsync(context.TenantId, context.UserId, file, ct));
    }
    catch (InvalidOperationException exception)
    {
        return Results.BadRequest(new { message = exception.Message });
    }
}).RequireAuthorization();

app.MapGet("/api/v1/files/{id:guid}", async (Guid id, ITenantContext context, LocalFileStorageService files, CancellationToken ct) =>
{
    var stored = await files.OpenAsync(context.TenantId, id, ct);
    return stored is null
        ? Results.NotFound()
        : Results.File(stored.Value.Stream, stored.Value.Metadata.ContentType, stored.Value.Metadata.OriginalName, enableRangeProcessing: true);
}).RequireAuthorization();

app.MapDelete("/api/v1/files/{id:guid}", async (Guid id, ITenantContext context, LocalFileStorageService files, CancellationToken ct) =>
    await files.DeleteAsync(context.TenantId, context.UserId, id, ct) ? Results.NoContent() : Results.NotFound())
    .RequireAuthorization("WorkspaceAdmin");

var auth = app.MapGroup("/api/v1/auth");
auth.MapPost("/register", async (RegisterRequest request, AuthService service, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.TenantName) || request.TenantName.Length > 120 ||
        string.IsNullOrWhiteSpace(request.FullName) || request.FullName.Length > 120 ||
        string.IsNullOrWhiteSpace(request.Email) || request.Email.Length > 254 ||
        request.Password is null || request.Password.Length < 12)
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["request"] = ["Tenant, name and valid email are required. Password must contain at least 12 characters."]
        });

    var result = await service.RegisterAsync(request, ct);
    return result is null
        ? Results.Conflict(new { message = "An account with this email already exists." })
        : Results.Accepted(value: new { message = "Registration received. Verify your email before signing in.", result.Email, result.VerificationRequired });
});
auth.MapPost("/verify-email", async (TokenRequest request, AuthService service, CancellationToken ct) =>
    await service.VerifyEmailAsync(request.Token, ct)
        ? Results.Ok(new { message = "Email verified. You can now sign in." })
        : Results.BadRequest(new { message = "The verification link is invalid or has expired." }));
auth.MapPost("/resend-verification", async (EmailRequest request, AuthService service, CancellationToken ct) =>
{
    await service.ResendVerificationAsync(request.Email, ct);
    return Results.Accepted(value: new { message = "If the account needs verification, a new link has been sent." });
});
auth.MapPost("/login", async (LoginRequest request, AuthService service, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrEmpty(request.Password))
        return Results.BadRequest(new { message = "Email and password are required." });
    var result = await service.LoginAsync(request, ct);
    return result is null
        ? Results.Unauthorized()
        : Results.Ok(result);
});
auth.MapPost("/refresh", async (RefreshRequest request, AuthService service, CancellationToken ct) =>
{
    var result = await service.RefreshAsync(request.RefreshToken, ct);
    return result is null ? Results.Unauthorized() : Results.Ok(result);
});
auth.MapPost("/logout", async (RefreshRequest request, AuthService service, CancellationToken ct) =>
{
    await service.LogoutAsync(request.RefreshToken, ct);
    return Results.Ok(new { message = "Refresh token revoked." });
});
auth.MapPost("/password/forgot", async (EmailRequest request, AuthService service, CancellationToken ct) =>
{
    await service.ForgotPasswordAsync(request.Email, ct);
    return Results.Accepted(value: new { message = "If an account exists for that email, password reset instructions have been sent." });
});
auth.MapPost("/password/reset", async (PasswordResetRequest request, AuthService service, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.Token) || request.Password is null || request.Password.Length < 12)
        return Results.BadRequest(new { message = "A valid reset token and a password of at least 12 characters are required." });
    return await service.ResetPasswordAsync(request.Token, request.Password, ct)
        ? Results.Ok(new { message = "Password changed. Sign in with your new password." })
        : Results.BadRequest(new { message = "The password reset link is invalid or has expired." });
});
auth.MapPost("/invitations/accept", async (InvitationAcceptanceRequest request, AuthService service, EntitlementService entitlements, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.FullName) || request.FullName.Length > 120 ||
        request.Password is null || request.Password.Length < 12 || string.IsNullOrWhiteSpace(request.Token))
        return Results.BadRequest(new { message = "A name, invitation token and password of at least 12 characters are required." });
    var tenantId = await service.FindValidInvitationTenantIdAsync(request.Token, ct);
    if (tenantId is null)
        return Results.BadRequest(new { message = "The invitation is invalid, expired, or already accepted." });
    try
    {
        await entitlements.EnsureCanAcceptInvitationAsync(tenantId.Value, ct);
    }
    catch (InvalidOperationException exception)
    {
        return Results.BadRequest(new { message = exception.Message });
    }
    var result = await service.AcceptInvitationAsync(request, ct);
    return result is null
        ? Results.BadRequest(new { message = "The invitation is invalid, expired, already accepted, or the email is already registered." })
        : Results.Ok(result);
});

app.MapGet("/api/v1/me", (System.Security.Claims.ClaimsPrincipal user) => Results.Ok(new
{
    subject = user.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? user.FindFirst("sub")?.Value,
    tenantId = user.FindFirst("tenant_id")?.Value,
    role = user.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value ?? user.FindFirst("role")?.Value,
    email = user.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value ?? user.FindFirst("email")?.Value
})).RequireAuthorization();

app.MapGet("/api/v1/workspaces", async (IWorkspaceService service, CancellationToken ct) =>
    Results.Ok(await service.GetWorkspacesAsync(ct))).RequireAuthorization();
app.MapGet("/api/v1/workspaces/{id:guid}", async (Guid id, IWorkspaceService service, CancellationToken ct) =>
{
    var result = await service.GetWorkspaceAsync(id, ct);
    return result is null ? Results.NotFound() : Results.Ok(result);
}).RequireAuthorization();
app.MapPost("/api/v1/workspaces", async (CreateWorkspaceRequest request, ITenantContext context, EntitlementService entitlements, IWorkspaceService service, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Length > 120)
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["name"] = ["Name is required and must be at most 120 characters."] });
    try
    {
        await entitlements.EnsureCanAddWorkspaceAsync(context.TenantId, ct);
        var workspace = await service.CreateWorkspaceAsync(request.Name.Trim(), ct);
        return Results.Created("/api/v1/workspaces/" + workspace.Id, workspace);
    }
    catch (InvalidOperationException exception)
    {
        return Results.BadRequest(new { message = exception.Message });
    }
    catch (DbUpdateException)
    {
        return Results.Conflict(new { message = "A workspace with this name already exists in the organization." });
    }
}).RequireAuthorization("WorkspaceAdmin");
app.MapPut("/api/v1/workspaces/{id:guid}", async (Guid id, CreateWorkspaceRequest request, IWorkspaceService service, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Length > 120)
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["name"] = ["Name is required and must be at most 120 characters."] });
    try
    {
        var workspace = await service.UpdateWorkspaceAsync(id, request.Name.Trim(), ct);
        return workspace is null ? Results.NotFound() : Results.Ok(workspace);
    }
    catch (DbUpdateException)
    {
        return Results.Conflict(new { message = "A workspace with this name already exists in the organization." });
    }
}).RequireAuthorization("WorkspaceAdmin");
app.MapDelete("/api/v1/workspaces/{id:guid}", async (Guid id, IWorkspaceService service, CancellationToken ct) =>
    await service.DeleteWorkspaceAsync(id, ct) ? Results.NoContent() : Results.NotFound())
    .RequireAuthorization("WorkspaceAdmin");

var tenant = app.MapGroup("/api/v1/tenant").RequireAuthorization();
tenant.MapGet("/billing", async (ITenantContext context, StripeBillingService billing, CancellationToken ct) =>
    Results.Ok(await billing.GetOverviewAsync(context.TenantId, ct)));
tenant.MapPost("/billing/checkout", async (BillingCheckoutRequest request, ITenantContext context, ClaimsPrincipal user, StripeBillingService billing, CancellationToken ct) =>
{
    var email = user.FindFirst(ClaimTypes.Email)?.Value ?? user.FindFirst("email")?.Value ?? string.Empty;
    try
    {
        var url = await billing.CreateCheckoutAsync(context.TenantId, email, request.PlanKey, ct);
        return Results.Ok(new { url });
    }
    catch (InvalidOperationException exception)
    {
        return Results.BadRequest(new { message = exception.Message });
    }
}).RequireAuthorization("TenantOwner");
tenant.MapPost("/billing/portal", async (ITenantContext context, StripeBillingService billing, CancellationToken ct) =>
{
    try
    {
        return Results.Ok(new { url = await billing.CreatePortalAsync(context.TenantId, ct) });
    }
    catch (InvalidOperationException exception)
    {
        return Results.BadRequest(new { message = exception.Message });
    }
}).RequireAuthorization("TenantOwner");
tenant.MapGet("/", async (ITenantContext context, TenantService service, CancellationToken ct) =>
{
    var result = await service.GetTenantAsync(context.TenantId, ct);
    return result is null ? Results.NotFound() : Results.Ok(result);
});
tenant.MapPatch("/", async (TenantUpdateRequest request, ITenantContext context, TenantService service, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Length > 120)
        return Results.BadRequest(new { message = "Organization name is required and must be at most 120 characters." });
    return await service.UpdateTenantNameAsync(context.TenantId, context.UserId, request.Name, ct)
        ? Results.NoContent()
        : Results.NotFound();
}).RequireAuthorization("TenantOwner");
tenant.MapGet("/members", async (ITenantContext context, TenantService service, CancellationToken ct) =>
    Results.Ok(await service.GetMembersAsync(context.TenantId, ct))).RequireAuthorization("TenantAdmin");
tenant.MapPost("/invitations", async (InvitationRequest request, ITenantContext context, EntitlementService entitlements, TenantService service, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.Email) || request.Email.Length > 254)
        return Results.BadRequest(new { message = "A valid email address is required." });
    try { await entitlements.EnsureCanAddMemberAsync(context.TenantId, ct); }
    catch (InvalidOperationException exception) { return Results.BadRequest(new { message = exception.Message }); }
    var invitation = await service.InviteAsync(context.TenantId, context.UserId, context.Role, request.Email, request.Role, ct);
    return invitation is null
        ? Results.Conflict(new { message = "The email is already registered, the role is invalid, or your role cannot invite this account type." })
        : Results.Created("/api/v1/tenant/members", invitation);
}).RequireAuthorization("TenantAdmin");
tenant.MapPut("/members/{memberId:guid}/role", async (Guid memberId, MemberRoleRequest request, ITenantContext context, TenantService service, CancellationToken ct) =>
    await service.UpdateMemberRoleAsync(context.TenantId, context.UserId, memberId, request.Role, ct)
        ? Results.NoContent()
        : Results.BadRequest(new { message = "The member does not exist, cannot be changed, or the requested role is not allowed." }))
    .RequireAuthorization("TenantOwner");
tenant.MapDelete("/members/{memberId:guid}", async (Guid memberId, ITenantContext context, TenantService service, CancellationToken ct) =>
    await service.RemoveMemberAsync(context.TenantId, context.UserId, memberId, ct)
        ? Results.NoContent()
        : Results.BadRequest(new { message = "The member does not exist, is the organization Owner, or cannot remove their own account." }))
    .RequireAuthorization("TenantOwner");
tenant.MapGet("/audit", async (int? take, ITenantContext context, TenantService service, CancellationToken ct) =>
    Results.Ok(await service.GetAuditEventsAsync(context.TenantId, take ?? 50, ct)))
    .RequireAuthorization("TenantAdmin");

if (ssoEnabled)
{
    auth.MapGet("/sso/start", () => Results.Challenge(
        new AuthenticationProperties { RedirectUri = "/api/v1/auth/sso/callback" },
        new[] { "oidc" }));
    auth.MapGet("/sso/callback", async (HttpContext context, AuthService service, IConfiguration config, CancellationToken ct) =>
    {
        var email = context.User.FindFirst(ClaimTypes.Email)?.Value ?? context.User.FindFirst("email")?.Value;
        var emailVerified = context.User.FindFirst("email_verified")?.Value;
        if (string.IsNullOrWhiteSpace(email) || !string.Equals(emailVerified, "true", StringComparison.OrdinalIgnoreCase))
            return Results.Problem(statusCode: 403, title: "The identity provider must return a verified email address.");
        var session = await service.LoginWithExternalIdentityAsync(email, ct);
        await context.SignOutAsync("sso-cookie");
        if (session is null)
            return Results.Problem(statusCode: 403, title: "This SSO identity is not linked to an active, verified organization account.");
        var encoded = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(session)));
        var baseUrl = (config["PUBLIC_WEB_URL"] ?? "http://localhost:5173").TrimEnd('/');
        return Results.Redirect(baseUrl + "/#sso=" + encoded);
    }).RequireAuthorization("SsoCookie");
}

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    app.Use(async (context, next) =>
    {
        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        context.Response.Headers["X-Frame-Options"] = "DENY";
        context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
        context.Response.Headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
        await next();
    });
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.Run();

public partial class Program;
public sealed record CreateWorkspaceRequest(string Name);
public sealed record TokenRequest(string Token);
public sealed record EmailRequest(string Email);
public sealed record RefreshRequest(string RefreshToken);
public sealed record PasswordResetRequest(string Token, string Password);
public sealed record InvitationRequest(string Email, string Role);
public sealed record MemberRoleRequest(string Role);
public sealed record TenantUpdateRequest(string Name);
public sealed record BillingCheckoutRequest(string PlanKey);
