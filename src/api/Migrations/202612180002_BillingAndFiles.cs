using EnterpriseSaaS.Api.Data;
using EnterpriseSaaS.Api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

namespace EnterpriseSaaS.Api.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("202612180002_BillingAndFiles")]
public sealed class BillingAndFiles : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE IF NOT EXISTS "Subscriptions" (
                "Id" uuid NOT NULL PRIMARY KEY,
                "TenantId" uuid NOT NULL REFERENCES "Tenants" ("Id") ON DELETE CASCADE,
                "PlanKey" character varying(40) NOT NULL,
                "Status" character varying(40) NOT NULL,
                "StripeCustomerId" character varying(100) NULL,
                "StripeSubscriptionId" character varying(100) NULL,
                "CurrentPeriodEnd" timestamp with time zone NULL,
                "CancelAtPeriodEnd" boolean NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                "UpdatedAt" timestamp with time zone NOT NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_Subscriptions_TenantId" ON "Subscriptions" ("TenantId");
            CREATE INDEX IF NOT EXISTS "IX_Subscriptions_StripeCustomerId" ON "Subscriptions" ("StripeCustomerId");
            CREATE INDEX IF NOT EXISTS "IX_Subscriptions_StripeSubscriptionId" ON "Subscriptions" ("StripeSubscriptionId");

            CREATE TABLE IF NOT EXISTS "StoredFiles" (
                "Id" uuid NOT NULL PRIMARY KEY,
                "TenantId" uuid NOT NULL REFERENCES "Tenants" ("Id") ON DELETE CASCADE,
                "UploadedByUserId" uuid NOT NULL,
                "OriginalName" character varying(180) NOT NULL,
                "StorageName" character varying(80) NOT NULL,
                "ContentType" character varying(100) NOT NULL,
                "SizeBytes" bigint NOT NULL,
                "Sha256" character varying(64) NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL
            );
            CREATE INDEX IF NOT EXISTS "IX_StoredFiles_TenantId_CreatedAt" ON "StoredFiles" ("TenantId", "CreatedAt");

            CREATE TABLE IF NOT EXISTS "StripeEventReceipts" (
                "Id" uuid NOT NULL PRIMARY KEY,
                "EventId" character varying(100) NOT NULL,
                "EventType" character varying(120) NOT NULL,
                "ProcessedAt" timestamp with time zone NOT NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_StripeEventReceipts_EventId" ON "StripeEventReceipts" ("EventId");
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DROP TABLE IF EXISTS "StripeEventReceipts";
            DROP TABLE IF EXISTS "StoredFiles";
            DROP TABLE IF EXISTS "Subscriptions";
            """);
    }

    protected override void BuildTargetModel(ModelBuilder modelBuilder)
    {
        modelBuilder.HasAnnotation("ProductVersion", "10.0.0")
            .HasAnnotation("Relational:MaxIdentifierLength", 63);
        NpgsqlModelBuilderExtensions.UseIdentityByDefaultColumns(modelBuilder);
        modelBuilder.Entity<Tenant>(entity =>
        {
            entity.Property(x => x.Id).ValueGeneratedOnAdd();
            entity.Property(x => x.Name).HasMaxLength(120).IsRequired();
            entity.Property(x => x.CreatedAt);
            entity.HasKey(x => x.Id);
            entity.ToTable("Tenants");
        });
        modelBuilder.Entity<User>(entity =>
        {
            entity.Property(x => x.Id).ValueGeneratedOnAdd();
            entity.Property(x => x.TenantId);
            entity.Property(x => x.Email).HasMaxLength(254).IsRequired();
            entity.Property(x => x.FullName).HasMaxLength(120).IsRequired();
            entity.Property(x => x.PasswordHash).IsRequired();
            entity.Property(x => x.Role).HasMaxLength(30).IsRequired();
            entity.Property(x => x.CreatedAt);
            entity.Property(x => x.EmailVerifiedAt);
            entity.Property(x => x.EmailVerificationTokenHash).HasMaxLength(128);
            entity.Property(x => x.EmailVerificationTokenExpiresAt);
            entity.Property(x => x.PasswordResetTokenHash).HasMaxLength(128);
            entity.Property(x => x.PasswordResetTokenExpiresAt);
            entity.Property(x => x.LastLoginAt);
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => x.Email).IsUnique();
            entity.HasOne(x => x.Tenant).WithMany(x => x.Users).HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Cascade);
            entity.ToTable("Users");
        });
        modelBuilder.Entity<Workspace>(entity =>
        {
            entity.Property(x => x.Id).ValueGeneratedOnAdd();
            entity.Property(x => x.TenantId);
            entity.Property(x => x.Name).HasMaxLength(120).IsRequired();
            entity.Property(x => x.CreatedAt).IsRequired();
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.TenantId, x.Name }).IsUnique();
            entity.ToTable("Workspaces");
        });
        modelBuilder.Entity<RefreshToken>(entity =>
        {
            entity.Property(x => x.Id).ValueGeneratedOnAdd();
            entity.Property(x => x.UserId);
            entity.Property(x => x.TokenHash).HasMaxLength(128).IsRequired();
            entity.Property(x => x.CreatedAt);
            entity.Property(x => x.ExpiresAt);
            entity.Property(x => x.RevokedAt);
            entity.Property(x => x.ReplacedByTokenHash);
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => x.TokenHash).IsUnique();
            entity.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            entity.ToTable("RefreshTokens");
        });
        modelBuilder.Entity<TenantInvitation>(entity =>
        {
            entity.Property(x => x.Id).ValueGeneratedOnAdd();
            entity.Property(x => x.TenantId);
            entity.Property(x => x.Email).HasMaxLength(254).IsRequired();
            entity.Property(x => x.Role).HasMaxLength(30).IsRequired();
            entity.Property(x => x.TokenHash).HasMaxLength(128).IsRequired();
            entity.Property(x => x.CreatedAt);
            entity.Property(x => x.ExpiresAt);
            entity.Property(x => x.AcceptedAt);
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => x.TokenHash).IsUnique();
            entity.HasIndex(x => new { x.TenantId, x.Email });
            entity.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Cascade);
            entity.ToTable("TenantInvitations");
        });
        modelBuilder.Entity<AuditEvent>(entity =>
        {
            entity.Property(x => x.Id).ValueGeneratedOnAdd();
            entity.Property(x => x.TenantId);
            entity.Property(x => x.UserId);
            entity.Property(x => x.Action).HasMaxLength(100).IsRequired();
            entity.Property(x => x.EntityType).HasMaxLength(100).IsRequired();
            entity.Property(x => x.EntityId).HasMaxLength(100);
            entity.Property(x => x.Details).HasMaxLength(2000);
            entity.Property(x => x.CreatedAt);
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.TenantId, x.CreatedAt });
            entity.ToTable("AuditEvents");
        });
        modelBuilder.Entity<Subscription>(entity =>
        {
            entity.Property(x => x.Id).ValueGeneratedOnAdd();
            entity.Property(x => x.TenantId);
            entity.Property(x => x.PlanKey).HasMaxLength(40).IsRequired();
            entity.Property(x => x.Status).HasMaxLength(40).IsRequired();
            entity.Property(x => x.StripeCustomerId).HasMaxLength(100);
            entity.Property(x => x.StripeSubscriptionId).HasMaxLength(100);
            entity.Property(x => x.CurrentPeriodEnd);
            entity.Property(x => x.CancelAtPeriodEnd);
            entity.Property(x => x.CreatedAt);
            entity.Property(x => x.UpdatedAt);
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => x.TenantId).IsUnique();
            entity.HasIndex(x => x.StripeCustomerId);
            entity.HasIndex(x => x.StripeSubscriptionId);
            entity.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Cascade);
            entity.ToTable("Subscriptions");
        });
        modelBuilder.Entity<StoredFile>(entity =>
        {
            entity.Property(x => x.Id).ValueGeneratedOnAdd();
            entity.Property(x => x.TenantId);
            entity.Property(x => x.UploadedByUserId);
            entity.Property(x => x.OriginalName).HasMaxLength(180).IsRequired();
            entity.Property(x => x.StorageName).HasMaxLength(80).IsRequired();
            entity.Property(x => x.ContentType).HasMaxLength(100).IsRequired();
            entity.Property(x => x.SizeBytes);
            entity.Property(x => x.Sha256).HasMaxLength(64).IsRequired();
            entity.Property(x => x.CreatedAt);
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.TenantId, x.CreatedAt });
            entity.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Cascade);
            entity.ToTable("StoredFiles");
        });
        modelBuilder.Entity<StripeEventReceipt>(entity =>
        {
            entity.Property(x => x.Id).ValueGeneratedOnAdd();
            entity.Property(x => x.EventId).HasMaxLength(100).IsRequired();
            entity.Property(x => x.EventType).HasMaxLength(120).IsRequired();
            entity.Property(x => x.ProcessedAt);
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => x.EventId).IsUnique();
            entity.ToTable("StripeEventReceipts");
        });
    }
}