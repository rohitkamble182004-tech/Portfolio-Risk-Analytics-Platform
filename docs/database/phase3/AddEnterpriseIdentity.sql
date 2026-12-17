START TRANSACTION;
CREATE TABLE audit_logs (
    "Id" uuid NOT NULL,
    "OrganizationId" uuid,
    "ActorUserId" uuid,
    "ActorType" character varying(32) NOT NULL,
    "Action" character varying(128) NOT NULL,
    "EntityType" character varying(128) NOT NULL,
    "EntityId" character varying(128),
    "CorrelationId" character varying(128),
    "TraceId" character varying(128),
    "IpAddress" character varying(64),
    "UserAgent" character varying(512),
    "PayloadJson" jsonb,
    "OccurredAtUtc" timestamp with time zone NOT NULL,
    CONSTRAINT "PK_audit_logs" PRIMARY KEY ("Id")
);

CREATE TABLE idempotency_records (
    "Id" uuid NOT NULL,
    "OrganizationId" uuid NOT NULL,
    "Key" character varying(256) NOT NULL,
    "RequestHash" character varying(128) NOT NULL,
    "Status" character varying(32) NOT NULL,
    "ResponseSnapshotJson" jsonb,
    "CreatedAtUtc" timestamp with time zone NOT NULL,
    "ExpiresAtUtc" timestamp with time zone,
    CONSTRAINT "PK_idempotency_records" PRIMARY KEY ("Id")
);

CREATE TABLE organizations (
    "Id" uuid NOT NULL,
    "Name" character varying(128) NOT NULL,
    "Slug" character varying(128) NOT NULL,
    "IsActive" boolean NOT NULL,
    "CreatedAtUtc" timestamp with time zone NOT NULL,
    "UpdatedAtUtc" timestamp with time zone NOT NULL,
    CONSTRAINT "PK_organizations" PRIMARY KEY ("Id")
);

CREATE TABLE permissions (
    "Id" uuid NOT NULL,
    "Name" character varying(128) NOT NULL,
    "NormalizedName" character varying(128) NOT NULL,
    "Description" character varying(512),
    "IsSystemPermission" boolean NOT NULL,
    CONSTRAINT "PK_permissions" PRIMARY KEY ("Id")
);

CREATE TABLE roles (
    "Id" uuid NOT NULL,
    "Name" character varying(128) NOT NULL,
    "NormalizedName" character varying(128) NOT NULL,
    "Description" character varying(512),
    "IsSystemRole" boolean NOT NULL,
    "CreatedAtUtc" timestamp with time zone NOT NULL,
    CONSTRAINT "PK_roles" PRIMARY KEY ("Id")
);

CREATE TABLE users (
    "Id" uuid NOT NULL,
    "Email" character varying(256) NOT NULL,
    "NormalizedEmail" character varying(256) NOT NULL,
    "PasswordHash" character varying(512) NOT NULL,
    "SecurityStamp" character varying(64) NOT NULL,
    "IsActive" boolean NOT NULL,
    "EmailConfirmed" boolean NOT NULL,
    "FailedLoginAttempts" integer NOT NULL,
    "LockoutEndUtc" timestamp with time zone,
    "CreatedAtUtc" timestamp with time zone NOT NULL,
    "UpdatedAtUtc" timestamp with time zone NOT NULL,
    CONSTRAINT "PK_users" PRIMARY KEY ("Id")
);

CREATE TABLE role_permissions (
    "Id" uuid NOT NULL,
    "RoleId" uuid NOT NULL,
    "PermissionId" uuid NOT NULL,
    CONSTRAINT "PK_role_permissions" PRIMARY KEY ("Id"),
    CONSTRAINT "FK_role_permissions_permissions_PermissionId" FOREIGN KEY ("PermissionId") REFERENCES permissions ("Id") ON DELETE CASCADE,
    CONSTRAINT "FK_role_permissions_roles_RoleId" FOREIGN KEY ("RoleId") REFERENCES roles ("Id") ON DELETE CASCADE
);

CREATE TABLE organization_members (
    "Id" uuid NOT NULL,
    "OrganizationId" uuid NOT NULL,
    "UserId" uuid NOT NULL,
    "JoinedAtUtc" timestamp with time zone NOT NULL,
    "IsActive" boolean NOT NULL,
    CONSTRAINT "PK_organization_members" PRIMARY KEY ("Id"),
    CONSTRAINT "FK_organization_members_organizations_OrganizationId" FOREIGN KEY ("OrganizationId") REFERENCES organizations ("Id") ON DELETE CASCADE,
    CONSTRAINT "FK_organization_members_users_UserId" FOREIGN KEY ("UserId") REFERENCES users ("Id") ON DELETE CASCADE
);

CREATE TABLE refresh_tokens (
    "Id" uuid NOT NULL,
    "UserId" uuid NOT NULL,
    "OrganizationId" uuid NOT NULL,
    "TokenHash" character varying(128) NOT NULL,
    "TokenFamilyId" uuid NOT NULL,
    "ExpiresAtUtc" timestamp with time zone NOT NULL,
    "RevokedAtUtc" timestamp with time zone,
    "ReplacedByTokenId" uuid,
    "CreatedAtUtc" timestamp with time zone NOT NULL,
    "CreatedByIpAddress" character varying(64),
    "UserAgent" character varying(512),
    CONSTRAINT "PK_refresh_tokens" PRIMARY KEY ("Id"),
    CONSTRAINT "FK_refresh_tokens_organizations_OrganizationId" FOREIGN KEY ("OrganizationId") REFERENCES organizations ("Id") ON DELETE CASCADE,
    CONSTRAINT "FK_refresh_tokens_users_UserId" FOREIGN KEY ("UserId") REFERENCES users ("Id") ON DELETE CASCADE
);

CREATE TABLE user_roles (
    "Id" uuid NOT NULL,
    "UserId" uuid NOT NULL,
    "RoleId" uuid NOT NULL,
    "OrganizationId" uuid NOT NULL,
    CONSTRAINT "PK_user_roles" PRIMARY KEY ("Id"),
    CONSTRAINT "FK_user_roles_organizations_OrganizationId" FOREIGN KEY ("OrganizationId") REFERENCES organizations ("Id") ON DELETE CASCADE,
    CONSTRAINT "FK_user_roles_roles_RoleId" FOREIGN KEY ("RoleId") REFERENCES roles ("Id") ON DELETE RESTRICT,
    CONSTRAINT "FK_user_roles_users_UserId" FOREIGN KEY ("UserId") REFERENCES users ("Id") ON DELETE CASCADE
);

CREATE INDEX "IX_audit_logs_Action" ON audit_logs ("Action");

CREATE INDEX "IX_audit_logs_ActorUserId" ON audit_logs ("ActorUserId");

CREATE INDEX "IX_audit_logs_OccurredAtUtc" ON audit_logs ("OccurredAtUtc");

CREATE INDEX "IX_audit_logs_OrganizationId" ON audit_logs ("OrganizationId");

CREATE INDEX "IX_audit_logs_OrganizationId_OccurredAtUtc" ON audit_logs ("OrganizationId", "OccurredAtUtc");

CREATE INDEX "IX_idempotency_records_ExpiresAtUtc" ON idempotency_records ("ExpiresAtUtc");

CREATE INDEX "IX_idempotency_records_OrganizationId" ON idempotency_records ("OrganizationId");

CREATE UNIQUE INDEX "IX_idempotency_records_OrganizationId_Key" ON idempotency_records ("OrganizationId", "Key");

CREATE INDEX "IX_organization_members_OrganizationId" ON organization_members ("OrganizationId");

CREATE UNIQUE INDEX "IX_organization_members_OrganizationId_UserId" ON organization_members ("OrganizationId", "UserId");

CREATE INDEX "IX_organization_members_UserId" ON organization_members ("UserId");

CREATE UNIQUE INDEX "IX_organizations_Slug" ON organizations ("Slug");

CREATE UNIQUE INDEX "IX_permissions_NormalizedName" ON permissions ("NormalizedName");

CREATE INDEX "IX_refresh_tokens_ExpiresAtUtc" ON refresh_tokens ("ExpiresAtUtc");

CREATE INDEX "IX_refresh_tokens_OrganizationId" ON refresh_tokens ("OrganizationId");

CREATE INDEX "IX_refresh_tokens_TokenFamilyId" ON refresh_tokens ("TokenFamilyId");

CREATE UNIQUE INDEX "IX_refresh_tokens_TokenHash" ON refresh_tokens ("TokenHash");

CREATE INDEX "IX_refresh_tokens_UserId" ON refresh_tokens ("UserId");

CREATE INDEX "IX_role_permissions_PermissionId" ON role_permissions ("PermissionId");

CREATE UNIQUE INDEX "IX_role_permissions_RoleId_PermissionId" ON role_permissions ("RoleId", "PermissionId");

CREATE UNIQUE INDEX "IX_roles_NormalizedName" ON roles ("NormalizedName");

CREATE INDEX "IX_user_roles_OrganizationId" ON user_roles ("OrganizationId");

CREATE INDEX "IX_user_roles_RoleId" ON user_roles ("RoleId");

CREATE INDEX "IX_user_roles_UserId" ON user_roles ("UserId");

CREATE UNIQUE INDEX "IX_user_roles_UserId_RoleId_OrganizationId" ON user_roles ("UserId", "RoleId", "OrganizationId");

CREATE UNIQUE INDEX "IX_users_NormalizedEmail" ON users ("NormalizedEmail");

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261207131039_AddEnterpriseIdentity', '10.0.15');

COMMIT;

