# Security Model - Phase 3

## 1. Authentication Security

### 1.1 JWT Access Tokens
- **Short-lived**: Access tokens have configurable lifetime (default 15 minutes).
- **Claims included**: `sub` (user ID), `org` (organization ID), `roles`, `permissions`, `security_stamp`, `iss`, `aud`, `iat`, `exp`.
- **Validation on every request**: Validate issuer, audience, signing key, lifetime, clock skew, security stamp, active membership/org, active session.
- **No refresh tokens in access tokens**: Refresh token values never embedded in JWT.
- **No JWT forwarding to Python**: Raw JWT not forwarded to Python gRPC engine; only verified claims used.

### 1.2 Refresh Tokens
- **Generation**: Cryptographically secure random (RandomNumberGenerator.GetBytes(32) then Base64 encode). Raw token returned only once.
- **Storage**: Only SHA-256 hash stored in database (`TokenHash` column). Raw token never stored in DB, JSON response, or browser localStorage.
- **Rotation**: Each refresh generates new refresh token, invalidates/rotates old one. `WasRotatedOrRevoked` flag set on old token.
- **Family reuse detection**: `TokenFamilyId` groups refresh tokens by user+organization. Reuse of a rotated/revoked token revokes the entire family.
- **Error code**: `refresh_token_reuse_detected` returned when reuse detected.
- **Expiration**: Configurable via `RefreshTokenOptions.ExpirationDays` (default 14).
- **Metadata**: `CreatedByIpAddress` and `UserAgent` stored for each refresh token.
- **Revocation**: `RevokedAtUtc` set when token is revoked (logout, logout-all, reuse detection, expiration).
- **ReplacedByTokenId**: Links replacement token to original.

### 1.3 Cookie Configuration (Browser Refresh Token Exchange)
- **HttpOnly**: JavaScript cannot access refresh token via `document.cookie`.
- **Secure**: Sent only over HTTPS (or localhost in development).
- **SameSite=Strict**: CSRF protection - cookie not sent in cross-site requests.
- **Cookie name**: `portfolio_risk_refresh`.
- **Path**: `/api/v1/auth` (refresh endpoint scope).
- **CSRF protection**: Safe unsafe browser requests (POST/PUT/DELETE) require `X-CSRF-Token` header with matching CSRF token value from response `csrfToken` field.

### 1.4 Password Handling
- **Hasher**: Modern password hasher with per-user salt and constant-time comparison (ASP.NET Core Identity `PasswordHasher<TUser>`).
- **Per-user salt**: Each user's hash includes a unique salt; not stored separately.
- **Policy**: Configurable via `PasswordPolicy` (MaxFailedAttempts, LockoutMinutes, required patterns for length/complexity).
- **Never logged**: Passwords, password hashes, raw tokens, or secrets never appear in log output (scrubbed by `SensitiveDataRedactor`).
- **Anti-enumeration**: Login returns generic `invalid_credentials` error code regardless of whether email exists. Lockout after `MaxFailedAttempts` failures with progressive `LockoutMinutes` delay.

### 1.5 Invalid Credentials Behavior
- **Error code**: Always `invalid_credentials` (not `invalid_email` or similar).
- **Message**: Generic "Invalid credentials." regardless of whether email exists.
- **Lockout**: After `MaxFailedAttempts` (default 5) failed attempts, account locked for `LockoutMinutes` (default 15).
- **Reset**: `ResetFailedLogin()` clears `FailedLoginAttempts` and `LockoutEndUtc`.

## 2. Authorization & Tenancy

### 2.1 Tenant Resolution from JWT Claims
- **OrganizationId**: Extracted from verified JWT claim. Client-supplied organizationId in request body/query/header IGNORED for tenant-scoped operations.
- **UserId**: Extracted from JWT `sub` claim. Client-supplied userId IGNORED.
- **Claims transformation**: JWT claims mapped to `ICurrentUser` and `ITenantContext` at request pipeline start.
- **System context**: Explicit, narrowly scoped `IsSystemContext` support for migrations, bootstrap, and background operations. Every system-context use must be explicit, auditable, and documented.

### 2.2 Policy-Based Authorization
- **Required permissions** (organized by domain):
  - **Organization**: `organization.read`, `organization.manage`
  - **Users**: `users.read`, `users.manage`
  - **Roles**: `roles.read`, `roles.manage`
  - **Portfolio** (future): `portfolio.read`, `portfolio.write`, `portfolio.delete`
  - **Risk**: `risk.calculate`
  - **Simulation**: `simulation.run`
  - **Risk limits**: `risklimits.read`, `risklimits.manage`
  - **Audit**: `audit.read`
  - **Recommendations**: `recommendations.read`

### 2.3 Permission Enforcement
- **Service**: `EfCorePermissionService.HasPermissionAsync(userId, organizationId, permission)`.
- **Lookup path**: `UserRoles` → `RolePermissions` → `Permissions` (all through EF Core with `IgnoreQueryFilters()` for security-sensitive reads).
- **Membership check**: `EfCoreSessionValidator.ValidateAsync(userId, organizationId, securityStamp, sessionId)` checks:
  1. User exists and is active
  2. Security stamp matches (prevents token reuse after password change)
  3. Organization membership is active (User → OrganizationMember)
  4. Refresh token session is active (not revoked, not expired)

### 2.3 Cross-Tenant Denial
- **Scenario**: User authenticated to Organization A attempts operation on Organization B resources.
- **Result**: Denied at the `EfCoreSessionValidator` level (membership check fails) and `EfCorePermissionService` level (permission lookup returns empty set).
- **HTTP**: 403 Forbidden with stable error code, no internal details.

### 2.4 Role-to-Permission Mapping
- **Structure**: Role → RolePermissions → Permissions
- **A user's permissions**: All permissions from all their roles within their organization.
- **System roles**: Pre-defined roles with fixed permission sets. Admin role has manage permissions. Owner role has additional privileges.
- **User roles**: Assigned during registration (OrganizationOwner default) or through admin workflow.

## 3. Audit Logging Model

### 3.1 AuditLog Entity Fields
- `Id` (GUID, generated)
- `OrganizationId` (GUID, from verified JWT claim)
- `ActorUserId` (GUID, from verified JWT claim, nullable for system events)
- `ActorType` (string, e.g., "user", "system", "api")
- `Action` (string, e.g., "user.registered", "user.login.succeeded", "user.refresh.succeeded", "user.refresh.reuse_detected", "user.logout", "user.logout_all", "organization.created", "organization.member.added", "organization.member.removed", "role.assigned", "role.revoked", "permission.changed", "security.policy.changed")
- `EntityType` (string, nullable, e.g., "user", "organization", "role", "permission")
- `EntityId` (string, nullable, the ID of the affected entity)
- `CorrelationId` (string, from request header or generated)
- `TraceId` (string, from Activity.Current or generated)
- `IpAddress` (string, from `HttpContext.Connection.RemoteIpAddress`)
- `UserAgent` (string, from request headers)
- `PayloadJson` (JSONB, safe metadata only - no passwords, tokens, secrets)
- `OccurredAtUtc` (DateTimeOffset, UTC)

### 3.2 Audit Event Pipeline
- **Registration**: On successful register → write `user.registered` audit log (within same transaction as user creation + role assignment + session issuance).
- **Login**: On successful login → write `user.login.succeeded` audit log (with correlation ID, IP, user agent).
- **Login failure**: Write `user.login.failed` audit log (with correlation ID, IP, user agent - no password or password hash).
- **Refresh**: On successful refresh → write `user.refresh.succeeded` audit log (with old token family ID, new token ID).
- **Refresh reuse**: On detected reuse → write `user.refresh.reuse_detected` audit log (with revoked family IDs).
- **Logout**: On logout → write `user.logout` audit log (with session ID being revoked).
- **Logout-all**: On logout-all → write `user.logout_all` audit log (with all revoked session IDs).

### 3.3 Data Sanitization in Audit
- **Never stored**: Passwords, refresh-token values, JWT values, connection strings, secrets.
- **Scrubbed before write**: `SensitiveDataRedactor.Redact()` applied to any payload before persisting to `PayloadJson`.
- **Correlation/Trace IDs**: Always included for traceability, but never contain sensitive values.

## 4. Security Hardening

### 4.1 Secret Leakage Prevention
- **SensitiveDataRedactor** scrubs these patterns before any logging or HTTP response:
  - `password`, `passwd`, `pwd` with `=value` patterns
  - `secret`, `client_secret`, `api_key`, `apikey`
  - `token`, `access_token`, `refresh_token`, `refreshtoken`
  - `jwt` (JWT regex pattern: `eyJhbGci...`)
  - `authorization` with `=value` patterns
  - `connectionstring`/`connection_string`/`connection strings` with `=value` patterns
  - Bearer tokens: `Bearer <token>` → `Bearer [REDACTED]`
- **ExceptionHandlingMiddleware**: `SensitiveDataRedactor.Redact(exception.ToString())` before logging. Returns safe `ProblemDetails` with no exception type/message/trace crossing HTTP.

### 4.2 Response Headers & Hardening
- **Security headers**: X-Content-Type-Options: nosniff, X-Frame-Options: DENY, Content-Security-Policy: default-src 'none', Referrer-Policy: no-referrer, Permissions-Policy: camera=(), microphone=(), geolocation=(), payment=().
- **HSTS**: Only when appropriate for deployment environment (not enabled by default in development).
- **Correlation ID**: `X-Correlation-ID` header propagated through entire request pipeline. Generated if not supplied, guaranteed to be valid UUID format.
- **Trace ID**: `Activity.Current`/ `TraceIdentifier` propagated for distributed tracing.

### 4.3 Rate Limiting
- **Login**: Max 5 failed attempts per 15 minutes (configurable via `PasswordPolicy.MaxFailedAttempts` and `PasswordPolicy.LockoutMinutes`).
- **Registration**: Configurable mode (InviteOnly/Open/AdminApproved). Rate-limited per IP/organization.
- **Refresh**: Rate-limited per refresh token/correlation ID.
- **Response**: 429 Too Many Requests with `Retry-After` header when limit exceeded.

### 4.4 Anti-Enumeration
- **Login**: Same error message for existing/unknown emails (`invalid_credentials`).
- **Register**: Anti-enumeration - first user becomes bootstrap owner; subsequent registrations respect configured mode (InviteOnly/Open/AdminApproved).
- **No email exposure**: Registration handler does not return whether email was accepted or rejected (returns success/failure based on business rules only).

### 4.5 ProblemDetails Contract
- **Format**: RFC 7807 `ProblemDetails` with `type`, `title`, `status`, `detail`, `instance`.
- **Extensions**: `errorCode` (stable string), `correlationId`, `traceId`.
- **No internal details**: No exception type, message, or stack trace in HTTP response body.
- **Stable error codes**: `invalid_credentials`, `invalid_refresh_token`, `refresh_token_reuse_detected`, `unauthorized`, `forbidden`, `not_found`, `internal_error`, `validation_failed`, `rate_limited`.

## 5. Infrastructure Security

### 5.1 Database Connection String
- **Never committed**: Connection string via `ConnectionStrings__PortfolioRisk` environment variable only.
- **Format**: `Host=host.docker.internal;Port=55433;Database=portfolio_risk;Username=postgres;Password=postgres`
- **Never in code**: Hardcoded connection strings prohibited.

### 5.2 EF Core Mapping Security
- **PasswordHash**: Stored as `varchar(512)`, never plaintext. Salt included in hash (Identity `PasswordHasher`).
- **RefreshToken TokenHash**: SHA-256 hash of raw token, stored as `varchar(128)`. Raw token never stored.
- **RowVersion**: `xmin` PostgreSQL system column, EF Core `IsRowVersion()`. No column created in schema - system-managed.
- **Query filters**: Tenant-scoped `OrganizationId` filters on `OrganizationMember`, `RefreshToken`, `AuditLog`, `IdempotencyRecord`. Explicit `IgnoreQueryFilters()` where system/claim-validated operations must read all state.

### 5.3 Migration Safety
- **Baseline**: `ExistingSchemaBaseline` contains ONLY the 4 existing tables. No new tables, no column changes.
- **Additive**: `AddEnterpriseIdentity` creates ONLY the 10 new enterprise tables. No existing table alterations.
- **Rollback**: Baseline drop would lose migration tracking. Additive rollback = drop new tables + remove migration history entries.
- **xmin mapping**: `IsRowVersion().HasColumnName("xmin")` uses PostgreSQL system column, no schema column created. Prevents concurrent modifications without separate timestamp column.

## 6. Threat Model

### 5.1 Attack Surface Summary
| Vector | Mitigation |
|--------|--------|
| JWT token theft | Short lifetime (15 min), rotation on refresh, HttpOnly cookies for refresh |
| Refresh token theft | HttpOnly+Secure+SameSite=Strict cookies; raw token never in JSON/localStorage |
| Cross-tenant access | JWT claim validation + session validator membership check + permission service |
| Password brute force | Rate limiting (5 failures/15 min), lockout (15 min), indistinct error messages |
| SQL injection | EF Core parameterized queries + Npgsql provider + `xmin` row-version mapping |
| Secret in logs | `SensitiveDataRedactor` scrubs before logging; `ProblemDetails` omits internals |
| CSRF | SameSite=Strict cookies + CSRF token for unsafe browser requests |
| Enumeration | Indistinguishable auth failures; no email existence reveal |

### 5.2 Data Classification
- **Public**: Health check status, API version, OpenAPI spec (development only)
- **Internal**: Correlation/trace IDs, audit events (actor, action, timestamp, safe metadata)
- **Confidential**: Password hashes, refresh token values, JWT values, connection strings, IP addresses (protected by redaction and HttpOnly cookies)
- **Restricted**: Security policies, RBAC configurations, migration scripts (not in source control commits)

### 5.3 Incident Response
- **Secret leak detected**: Rotate all refresh tokens, invalidate active sessions, rotate signing key, audit log review.
- **JWT compromise**: Rotate signing key, invalidate all refresh tokens, force password reset for all users.
- **Database breach**: Audit log review, token family revocation, password policy enforcement, connection string rotation.

## 6. Compliance & Known Limitations

### 6.1 Compliance Nods
- No plaintext secrets in source code or commits
- All secrets via environment variables (`ConnectionStrings__PortfolioRisk`, `Jwt__SigningKey`, `Registration__Mode`, `PasswordPolicy:MaxFailedAttempts`, `PasswordPolicy:LockoutMinutes`, `RefreshTokenOptions:ExpirationDays`)
- Audit logging for security-critical events
- Correlation/trace ID propagation for distributed tracing
- Rate limiting to prevent denial-of-service
- Secure cookie configuration (HttpOnly, Secure, SameSite=Strict)

### 6.2 Known Limitations
- **Windows Application Control**: Test DLL execution blocked. Docker linux-copy verification required.
- **Testcontainers PostgreSQL**: Version compatibility issues with `PostgreSqlBuilder` constructor. Fixed with explicit image constructor.
- **No Redis/OAuth2/SAML**: Phase 3 uses simple JWT refresh with cookie-based refresh token exchange.
- **No password rotation**: Passwords changed through existing identity management flow only.
- **No OAuth2 refresh token grant**: Phase 3 uses custom refresh token flow with family tracking.
- **Ongoing**: Full test suite verification pending Windows environment constraints.

---
*Document generated as part of Phase 3 foundation implementation. All security decisions based on threat modeling and defense-in-depth principles. No Phase 4 work has started.*