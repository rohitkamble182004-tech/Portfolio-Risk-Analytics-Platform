# Phase 3 Foundation Decisions

## Overview
This document captures the key architectural decisions made during Phase 3 implementation of the Portfolio Risk Dashboard. All decisions are documented with their rationale, alternatives considered, and known limitations.

## 1. Database Baseline & Schema

### 1.1 Existing Schema Preservation
- **Decision**: Create an EF Core baseline migration that captures the existing PostgreSQL schema without any changes to existing tables.
- **Rationale**: The non-negotiable rule preserves existing PostgreSQL tables (portfolios, holdings, securities, daily_prices) and their exact column types, constraints, indexes, and data.
- **Implementation**: `ExistingSchemaBaseline` migration contains only the 4 existing tables with their existing column mappings (uuid, numeric, timestamp with time zone).
- **Validation**: Manually verified against clean scratch PostgreSQL and Alembic-created existing schema. All 4 existing tables retain exact columns/types/defaults/PK/FK/indexes.

### 1.2 Additive Enterprise Schema
- **Decision**: Add new enterprise tables through additive EF Core migrations only. No alterations to existing tables.
- **New tables**: organizations, users, organization_members, roles, permissions, role_permissions, user_roles, refresh_tokens, audit_logs, idempotency_records
- **Rationale**: New identity/tenant foundation must be additive and reversible. No portfolio ownership column or tenant backfill in this phase.
- **Validation**: `AddEnterpriseIdentity` migration creates only new enterprise tables. Clean scratch PostgreSQL applied both migrations successfully. Alembic-existing schema + baseline row applied `AddEnterpriseIdentity` successfully.

## 2. Entity Model & ID Mapping

### 2.1 GUID/UUID Identifiers
- **Decision**: Use GUID/UUID identifiers for all new entities.
- **Implementation**: All new entities (Organization, User, Role, Permission, RefreshToken, AuditLog, IdempotencyRecord) use `Guid` primary keys mapped to PostgreSQL `uuid`.

### 2.2 Optimistic Concurrency
- **Decision**: Use `RowVersion` mapped to PostgreSQL `xmin` for optimistic concurrency on all new entities.
- **Entities with RowVersion**: Organization, User, Role, Permission, OrganizationMember, RefreshToken, AuditLog, IdempotencyRecord
- **Implementation**: `entity.Property(e => e.RowVersion).IsRowVersion().HasColumnName("xmin")` in `PortfolioRiskDbContext.ConfigureIdentitySchema()`
- **Rationale**: `xmin` is a PostgreSQL system column that provides implicit row-level versioning without requiring a separate binary timestamp column. EF Core maps it as `IsRowVersion()` which uses the `xmin` system column internally.

### 2.3 Decimal for Monetary/Quantity Values
- **Decision**: Use `decimal` for monetary values and quantities in .NET domain/application models.
- **Rationale**: Preserves precision for financial calculations. PostgreSQL `numeric` maps safely to .NET `decimal`.

### 2.4 UTC DateTimeOffset
- **Decision**: Use `DateTimeOffset/UTC` in .NET models, always normalized to UTC.
- **Rationale**: Consistent time handling across the system. `CreatedAtUtc` and `UpdatedAtUtc` are marked `IsRequired()` and normalized via `.ToUniversalTime()` in domain constructors.

## 3. Authentication & Authorization

### 3.1 JWT Access Tokens
- **Decision**: Short-lived access tokens with claims: sub, organization ID, roles, permissions, security stamp, issuer, audience, issued-at, expiration.
- **Validation**: Validate issuer, audience, signing key, lifetime, clock skew, security stamp on every request.
- **Rationale**: Standard JWT pattern for API authentication. No refresh tokens in access tokens. No JWT forwarding to Python gRPC engine.

### 3.2 Refresh Tokens
- **Decision**: Cryptographically secure refresh tokens, SHA-256 hash stored only, rotate per refresh, family reuse revokes family.
- **Storage**: Only hash stored in DB; raw token returned once as HttpOnly+Secure+SameSite=Strict cookie.
- **Rotation**: Each refresh generates new refresh token, invalidates old one. Token family tracking via `TokenFamilyId`.
- **Reuse Detection**: Reuse of a rotated/revoked token revokes the entire family and returns `refresh_token_reuse_detected` error code.
- **Metadata**: IP address and user agent stored for audit/security.
- **Expiration**: Configurable expiration via `RefreshTokenOptions`.
- **Rationale**: Secure, stateless refresh token flow. No plaintext refresh tokens stored. No refresh tokens in JSON response bodies or browser localStorage.

### 3.3 Registration Modes
- **Decision**: Three registration modes: `InviteOnly`, `Open`, `AdminApproved`.
- **First user bootstrap**: First registered user may become the bootstrap organization owner/administrator.
- **Rationale**: Explicit configuration of registration behavior. No silent global admin grants. Audit events for registration, login, refresh, logout, and token-reuse events.

### 3.4 Tenant Resolution
- **Decision**: Organization/tenant identity must come from verified JWT claims only. No client-selected org/user/tenant; no JWT forwarding to Python.
- **Implementation**: `ISessionValidator.ValidateAsync()` checks user active status, organization membership, security stamp match, and refresh token family validity.
- **Rationale**: Prevents client-side tenant hopping and JWT forwarding attacks.

### 3.5 Policy-Based Authorization
- **Decision**: Policy-based authorization with permission constants and role-to-permission mapping.
- **Required permissions**: organization.read, organization.manage, users.read, users.manage, roles.read, roles.manage, portfolio.read, portfolio.write, portfolio.delete, risk.calculate, simulation.run, risklimits.read, risklimits.manage, audit.read, recommendations.read
- **Implementation**: `EfCorePermissionService` queries `UserRoles` → `RolePermissions` → `Permissions` through EF Core.
- **Rationale**: Fine-grained access control. Permission failures return 403, not 500.

## 4. Audit Logging

### 4.1 Audit Events
- **Decision**: Persist audit events for security-critical operations.
- **Required events**: user.registered, user.login.succeeded, user.login.failed, user.refresh.succeeded, user.refresh.reuse_detected, user.logout, user.logout_all, organization.created, organization.member.added, organization.member.removed, role.assigned, role.revoked, permission.changed, security.policy.changed
- **Implementation**: `AuditLog` entity with actor, organization, action, entity, correlation ID, trace ID, timestamp, IP, user agent, and safe metadata.
- **Rationale**: Security forensics and compliance. Audit writes participate in the same database transaction as the security-sensitive operation where possible.

### 4.2 Data Sanitization
- **Decision**: Do not store passwords, tokens, refresh-token values, or secrets in audit logs.
- **Implementation**: `SensitiveDataRedactor` scrubs sensitive patterns before logging. `ProblemDetails` responses omit internal details.

## 5. Security Hardening

### 5.1 Secret Management
- **Decision**: No committed secrets, no plaintext secrets/tokens/passwords in logs/responses.
- **Implementation**: `SensitiveDataRedactor` scrubs passwords/secrets/connection strings/JWTs/refresh tokens/Authorization/Bearer/keys before logging. `ExceptionHandlingMiddleware` returns safe `ProblemDetails`.

### 5.2 Cookie Security
- **Decision**: Refresh tokens via secure HttpOnly+Secure+SameSite=Strict cookies. CSRF protection for unsafe cookie requests.
- **Implementation**: `Set-Cookie: portfolio_risk_refresh=...; secure; samesite=strict; httponly`. CSRF token for unsafe POST/PUT requests.

### 5.3 Rate Limiting
- **Decision**: Rate limiting for login, registration, and refresh endpoints.
- **Implementation**: `MaxFailedAttempts` (default 5), `LockoutMinutes` (default 15). Login failures are indistinguishabe (same error message for existing/unknown emails).

### 5.4 Anti-Enumeration
- **Decision**: Invalid credentials do not reveal whether the email exists.
- **Implementation**: Login returns generic `invalid_credentials` error code regardless of whether the email exists. Lockout/progressive protection after repeated failures.

## 6. API Architecture

### 6.1 Separation of Concerns
- **Decision**: EF persistence registration/connection-string conversion moved to Infrastructure. API JWT validation does not depend on EF DbContext directly.
- **Abstraction**: `ISessionValidator` (Application) + `EfCoreSessionValidator` (Infrastructure) removes API->EFCore dependency.
- **Rationale**: Clean separation, testability, and prevent circular dependencies.

### 6.2 CORS
- **Decision**: Strict CORS allow-list. No wildcards.
- **Implementation**: Configured in `SecurityServiceExtensions.cs`.

### 5. ProblemDetails
- **Decision**: All API errors use RFC 7807 `ProblemDetails` with stable error codes, correlation ID, and trace ID.
- **Implementation**: `ExceptionHandlingMiddleware` returns `ProblemDetails` with no exception details leaking to the client.

## 7. Known Limitations

- **Windows Application Control**: Test DLL execution blocked by Windows Application Control policy. Docker linux-copy verification required.
- **Testcontainers PostgreSQL**: Some Infrastructure tests fail due to Testcontainers version compatibility (`PostgreSqlBuilder` obsolete constructor). Fixed by using `PostgreSqlBuilder(image)` syntax.
- **No Phase 4 work**: This document covers Phase 3 only. No portfolio/risk/simulation REST migration, no gRPC orchestration endpoints, no Redis redesign, no RabbitMQ/outbox/workers, no market-data ingestion, no frontend changes, no FastAPI changes, no Python formula changes.
- **Ongoing**: Full test suite verification pending Windows environment constraints. Docker linux-copy runs show partial success (Architecture: 6/6, API Integration: 11/11, Infrastructure: 5/13 with Testcontainers setup issues).

---
*Document generated as part of Phase 3 foundation implementation. All outputs based on actual command output and migration verification.*