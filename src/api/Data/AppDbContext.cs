using EnterpriseSaaS.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseSaaS.Api.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Workspace> Workspaces => Set<Workspace>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<TenantInvitation> TenantInvitations => Set<TenantInvitation>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();
    public DbSet<Subscription> Subscriptions => Set<Subscription>();
    public DbSet<StoredFile> StoredFiles => Set<StoredFile>();
    public DbSet<StripeEventReceipt> StripeEventReceipts => Set<StripeEventReceipt>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var tenant = modelBuilder.Entity<Tenant>();
        tenant.HasKey(x => x.Id);
        tenant.Property(x => x.Name).HasMaxLength(120).IsRequired();

        var user = modelBuilder.Entity<User>();
        user.HasKey(x => x.Id);
        user.Property(x => x.Email).HasMaxLength(254).IsRequired();
        user.Property(x => x.FullName).HasMaxLength(120).IsRequired();
        user.Property(x => x.PasswordHash).IsRequired();
        user.Property(x => x.Role).HasMaxLength(30).IsRequired();
        user.Property(x => x.EmailVerificationTokenHash).HasMaxLength(128);
        user.Property(x => x.PasswordResetTokenHash).HasMaxLength(128);
        user.HasIndex(x => x.Email).IsUnique();
        user.HasOne(x => x.Tenant).WithMany(x => x.Users).HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Cascade);

        var workspace = modelBuilder.Entity<Workspace>();
        workspace.HasKey(x => x.Id);
        workspace.Property(x => x.Name).HasMaxLength(120).IsRequired();
        workspace.Property(x => x.CreatedAt).IsRequired();
        workspace.HasIndex(x => new { x.TenantId, x.Name }).IsUnique();

        var refreshToken = modelBuilder.Entity<RefreshToken>();
        refreshToken.HasKey(x => x.Id);
        refreshToken.Property(x => x.TokenHash).HasMaxLength(128).IsRequired();
        refreshToken.HasIndex(x => x.TokenHash).IsUnique();
        refreshToken.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);

        var invitation = modelBuilder.Entity<TenantInvitation>();
        invitation.HasKey(x => x.Id);
        invitation.Property(x => x.Email).HasMaxLength(254).IsRequired();
        invitation.Property(x => x.Role).HasMaxLength(30).IsRequired();
        invitation.Property(x => x.TokenHash).HasMaxLength(128).IsRequired();
        invitation.HasIndex(x => x.TokenHash).IsUnique();
        invitation.HasIndex(x => new { x.TenantId, x.Email });
        invitation.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Cascade);

        var subscription = modelBuilder.Entity<Subscription>();
        subscription.HasKey(x => x.Id);
        subscription.Property(x => x.PlanKey).HasMaxLength(40).IsRequired();
        subscription.Property(x => x.Status).HasMaxLength(40).IsRequired();
        subscription.Property(x => x.StripeCustomerId).HasMaxLength(100);
        subscription.Property(x => x.StripeSubscriptionId).HasMaxLength(100);
        subscription.HasIndex(x => x.TenantId).IsUnique();
        subscription.HasIndex(x => x.StripeCustomerId);
        subscription.HasIndex(x => x.StripeSubscriptionId);
        subscription.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Cascade);

        var storedFile = modelBuilder.Entity<StoredFile>();
        storedFile.HasKey(x => x.Id);
        storedFile.Property(x => x.OriginalName).HasMaxLength(180).IsRequired();
        storedFile.Property(x => x.StorageName).HasMaxLength(80).IsRequired();
        storedFile.Property(x => x.ContentType).HasMaxLength(100).IsRequired();
        storedFile.Property(x => x.Sha256).HasMaxLength(64).IsRequired();
        storedFile.HasIndex(x => new { x.TenantId, x.CreatedAt });
        storedFile.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Cascade);

        var stripeReceipt = modelBuilder.Entity<StripeEventReceipt>();
        stripeReceipt.HasKey(x => x.Id);
        stripeReceipt.Property(x => x.EventId).HasMaxLength(100).IsRequired();
        stripeReceipt.Property(x => x.EventType).HasMaxLength(120).IsRequired();
        stripeReceipt.HasIndex(x => x.EventId).IsUnique();

        var audit = modelBuilder.Entity<AuditEvent>();
        audit.HasKey(x => x.Id);
        audit.Property(x => x.Action).HasMaxLength(100).IsRequired();
        audit.Property(x => x.EntityType).HasMaxLength(100).IsRequired();
        audit.Property(x => x.EntityId).HasMaxLength(100);
        audit.Property(x => x.Details).HasMaxLength(2000);
        audit.HasIndex(x => new { x.TenantId, x.CreatedAt });
    }
}