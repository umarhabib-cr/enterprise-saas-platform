using EnterpriseSaaS.Api.Data;
using EnterpriseSaaS.Api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

namespace EnterpriseSaaS.Api.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("202612180001_InitialSchema")]
public sealed class InitialSchema : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE IF NOT EXISTS "Tenants" (
                "Id" uuid NOT NULL PRIMARY KEY,
                "Name" character varying(120) NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL
            );

            CREATE TABLE IF NOT EXISTS "Users" (
                "Id" uuid NOT NULL PRIMARY KEY,
                "TenantId" uuid NOT NULL REFERENCES "Tenants" ("Id") ON DELETE CASCADE,
                "Email" character varying(254) NOT NULL,
                "FullName" character varying(120) NOT NULL,
                "PasswordHash" text NOT NULL,
                "Role" character varying(30) NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                "EmailVerifiedAt" timestamp with time zone NULL,
                "EmailVerificationTokenHash" character varying(128) NULL,
                "EmailVerificationTokenExpiresAt" timestamp with time zone NULL,
                "PasswordResetTokenHash" character varying(128) NULL,
                "PasswordResetTokenExpiresAt" timestamp with time zone NULL,
                "LastLoginAt" timestamp with time zone NULL
            );

            ALTER TABLE "Users" ADD COLUMN IF NOT EXISTS "EmailVerifiedAt" timestamp with time zone NULL;
            ALTER TABLE "Users" ADD COLUMN IF NOT EXISTS "EmailVerificationTokenHash" character varying(128) NULL;
            ALTER TABLE "Users" ADD COLUMN IF NOT EXISTS "EmailVerificationTokenExpiresAt" timestamp with time zone NULL;
            ALTER TABLE "Users" ADD COLUMN IF NOT EXISTS "PasswordResetTokenHash" character varying(128) NULL;
            ALTER TABLE "Users" ADD COLUMN IF NOT EXISTS "PasswordResetTokenExpiresAt" timestamp with time zone NULL;
            ALTER TABLE "Users" ADD COLUMN IF NOT EXISTS "LastLoginAt" timestamp with time zone NULL;

            CREATE TABLE IF NOT EXISTS "Workspaces" (
                "Id" uuid NOT NULL PRIMARY KEY,
                "TenantId" uuid NOT NULL,
                "Name" character varying(120) NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL
            );

            CREATE TABLE IF NOT EXISTS "RefreshTokens" (
                "Id" uuid NOT NULL PRIMARY KEY,
                "UserId" uuid NOT NULL REFERENCES "Users" ("Id") ON DELETE CASCADE,
                "TokenHash" character varying(128) NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                "ExpiresAt" timestamp with time zone NOT NULL,
                "RevokedAt" timestamp with time zone NULL,
                "ReplacedByTokenHash" character varying(128) NULL
            );

            CREATE TABLE IF NOT EXISTS "TenantInvitations" (
                "Id" uuid NOT NULL PRIMARY KEY,
                "TenantId" uuid NOT NULL REFERENCES "Tenants" ("Id") ON DELETE CASCADE,
                "Email" character varying(254) NOT NULL,
                "Role" character varying(30) NOT NULL,
                "TokenHash" character varying(128) NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                "ExpiresAt" timestamp with time zone NOT NULL,
                "AcceptedAt" timestamp with time zone NULL
            );

            CREATE TABLE IF NOT EXISTS "AuditEvents" (
                "Id" uuid NOT NULL PRIMARY KEY,
                "TenantId" uuid NOT NULL,
                "UserId" uuid NULL,
                "Action" character varying(100) NOT NULL,
                "EntityType" character varying(100) NOT NULL,
                "EntityId" character varying(100) NULL,
                "Details" character varying(2000) NULL,
                "CreatedAt" timestamp with time zone NOT NULL
            );

            CREATE UNIQUE INDEX IF NOT EXISTS "IX_Users_Email" ON "Users" ("Email");
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_Workspaces_TenantId_Name" ON "Workspaces" ("TenantId", "Name");
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_RefreshTokens_TokenHash" ON "RefreshTokens" ("TokenHash");
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_TenantInvitations_TokenHash" ON "TenantInvitations" ("TokenHash");
            CREATE INDEX IF NOT EXISTS "IX_TenantInvitations_TenantId_Email" ON "TenantInvitations" ("TenantId", "Email");
            CREATE INDEX IF NOT EXISTS "IX_AuditEvents_TenantId_CreatedAt" ON "AuditEvents" ("TenantId", "CreatedAt");
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DROP TABLE IF EXISTS "AuditEvents";
            DROP TABLE IF EXISTS "TenantInvitations";
            DROP TABLE IF EXISTS "RefreshTokens";
            DROP TABLE IF EXISTS "Workspaces";
            DROP TABLE IF EXISTS "Users";
            DROP TABLE IF EXISTS "Tenants";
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
    }
}