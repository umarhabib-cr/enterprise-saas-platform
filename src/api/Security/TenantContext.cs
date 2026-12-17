using System.Security.Claims;

namespace EnterpriseSaaS.Api.Security;

public sealed class TenantContext(IHttpContextAccessor accessor) : ITenantContext
{
    public Guid TenantId
    {
        get
        {
            var value = accessor.HttpContext?.User.FindFirstValue("tenant_id");
            return Guid.TryParse(value, out var tenantId) ? tenantId : Guid.Empty;
        }
    }
}
