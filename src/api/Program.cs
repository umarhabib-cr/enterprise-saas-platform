using System.Text;
using EnterpriseSaaS.Api.Data;
using EnterpriseSaaS.Api.Security;
using EnterpriseSaaS.Api.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("Database")
    ?? builder.Configuration["DATABASE_URL"]
    ?? "Host=localhost;Port=5432;Database=saas_platform;Username=saas_app;Password=local-only-change-me";
var signingKey = builder.Configuration["Jwt:SigningKey"]
    ?? builder.Configuration["JWT_SIGNING_KEY"]
    ?? (builder.Environment.IsDevelopment() ? "local-development-key-change-before-deploy-123456789" : null);
if (string.IsNullOrWhiteSpace(signingKey) || Encoding.UTF8.GetByteCount(signingKey) < 32)
    throw new InvalidOperationException("JWT signing key must contain at least 32 UTF-8 bytes.");

builder.Services.AddDbContext<AppDbContext>(options => options.UseNpgsql(connectionString));
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ITenantContext, TenantContext>();
builder.Services.AddScoped<IWorkspaceService, WorkspaceService>();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidIssuer = builder.Configuration["JWT_ISSUER"] ?? "EnterpriseSaaS",
        ValidateAudience = true,
        ValidAudience = builder.Configuration["JWT_AUDIENCE"] ?? "EnterpriseSaaS.Web",
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)),
        ClockSkew = TimeSpan.FromSeconds(30)
    };
});
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("WorkspaceAdmin", policy => policy.RequireAuthenticatedUser().RequireRole("Owner", "Admin"));
});
builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
{
    var origin = builder.Configuration["WEB_ORIGIN"] ?? "http://localhost:5173";
    policy.WithOrigins(origin).AllowAnyHeader().AllowAnyMethod();
}));
builder.Services.AddHealthChecks().AddDbContextCheck<AppDbContext>();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();
app.UseExceptionHandler(handler => handler.Run(async context =>
{
    context.Response.StatusCode = StatusCodes.Status500InternalServerError;
    context.Response.ContentType = "application/problem+json";
    await context.Response.WriteAsJsonAsync(new { title = "An unexpected error occurred.", status = 500 });
}));
app.UseCors();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/", () => Results.Ok(new { name = "Enterprise SaaS Platform API", version = "1.0.0" }));
app.MapHealthChecks("/health");
app.MapGet("/api/v1/me", (System.Security.Claims.ClaimsPrincipal user) =>
    Results.Ok(new { subject = user.FindFirst("sub")?.Value, tenantId = user.FindFirst("tenant_id")?.Value, role = user.FindFirst("role")?.Value }))
    .RequireAuthorization();

app.MapGet("/api/v1/workspaces", async (IWorkspaceService service, CancellationToken ct) =>
    Results.Ok(await service.GetWorkspacesAsync(ct))).RequireAuthorization();

app.MapPost("/api/v1/workspaces", async (CreateWorkspaceRequest request, IWorkspaceService service, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Length > 120)
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["name"] = ["Name is required and must be at most 120 characters."] });
    var workspace = await service.CreateWorkspaceAsync(request.Name.Trim(), ct);
    return Results.Created($"/api/v1/workspaces/{workspace.Id}", workspace);
}).RequireAuthorization("WorkspaceAdmin");

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.Run();

public partial class Program;
public sealed record CreateWorkspaceRequest(string Name);
