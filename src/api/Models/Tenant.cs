namespace EnterpriseSaaS.Api.Models;
public sealed class Tenant { public Guid Id { get; set; } = Guid.NewGuid(); public string Name { get; set; } = string.Empty; public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow; public ICollection<User> Users { get; set; } = new List<User>(); }
