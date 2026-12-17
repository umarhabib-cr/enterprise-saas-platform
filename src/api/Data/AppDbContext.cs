using EnterpriseSaaS.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseSaaS.Api.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Workspace> Workspaces => Set<Workspace>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var workspace = modelBuilder.Entity<Workspace>();
        workspace.HasKey(x => x.Id);
        workspace.Property(x => x.Name).HasMaxLength(120).IsRequired();
        workspace.Property(x => x.CreatedAt).IsRequired();
        workspace.HasIndex(x => new { x.TenantId, x.Name }).IsUnique();
    }
}
