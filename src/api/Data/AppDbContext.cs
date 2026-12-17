using EnterpriseSaaS.Api.Models;
using Microsoft.EntityFrameworkCore;
namespace EnterpriseSaaS.Api.Data;
public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options) {
 public DbSet<Tenant> Tenants => Set<Tenant>(); public DbSet<User> Users => Set<User>(); public DbSet<Workspace> Workspaces => Set<Workspace>();
 protected override void OnModelCreating(ModelBuilder modelBuilder) {
 var tenant=modelBuilder.Entity<Tenant>(); tenant.HasKey(x=>x.Id); tenant.Property(x=>x.Name).HasMaxLength(120).IsRequired();
 var user=modelBuilder.Entity<User>(); user.HasKey(x=>x.Id); user.Property(x=>x.Email).HasMaxLength(254).IsRequired(); user.Property(x=>x.FullName).HasMaxLength(120).IsRequired(); user.Property(x=>x.PasswordHash).IsRequired(); user.Property(x=>x.Role).HasMaxLength(30).IsRequired(); user.HasIndex(x=>x.Email).IsUnique(); user.HasOne(x=>x.Tenant).WithMany(x=>x.Users).HasForeignKey(x=>x.TenantId).OnDelete(DeleteBehavior.Cascade);
 var workspace=modelBuilder.Entity<Workspace>(); workspace.HasKey(x=>x.Id); workspace.Property(x=>x.Name).HasMaxLength(120).IsRequired(); workspace.Property(x=>x.CreatedAt).IsRequired(); workspace.HasIndex(x=>new{x.TenantId,x.Name}).IsUnique(); }
}
