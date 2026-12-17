using System.Security.Claims;

namespace EnterpriseSaaS.Api.Security;

public sealed class TenantContext(IHttpContextAccessor accessor) : ITenantContext
{
    private ClaimsPrincipal? User => accessor.HttpContext?.User;

    public Guid TenantId => Guid.TryParse(User?.FindFirstValue("tenant_id"), out var id) ? id : Guid.Empty;
    public Guid UserId => Guid.TryParse(User?.FindFirstValue(ClaimTypes.NameIdentifier) ?? User?.FindFirstValue("sub"), out var id) ? id : Guid.Empty;
    public string Role => User?.FindFirstValue(ClaimTypes.Role) ?? User?.FindFirstValue("role") ?? string.Empty;
}