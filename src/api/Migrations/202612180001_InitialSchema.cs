using EnterpriseSaaS.Api.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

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
}