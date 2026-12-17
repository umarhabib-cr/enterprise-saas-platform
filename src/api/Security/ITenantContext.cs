namespace EnterpriseSaaS.Api.Security;

public interface ITenantContext
{
    Guid TenantId { get; }
}
