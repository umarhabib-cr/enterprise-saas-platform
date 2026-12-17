namespace EnterpriseSaaS.Api.Security;

public interface ITenantContext
{
    Guid TenantId { get; }
    Guid UserId { get; }
    string Role { get; }
}