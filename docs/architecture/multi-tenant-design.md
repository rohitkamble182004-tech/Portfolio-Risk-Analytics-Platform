# Multi-tenant design (Portfolio-Risk-Dashboard)

## Tenancy rule

- **Personal workspace by default.** In `Open` registration mode, each successful self-service registration creates a new `Organization` (workspace) and makes the new user its `OrganizationOwner`.
- **One organization per user by default; multiple memberships possible later.** The schema already supports many-to-many membership (`organization_members`) and per-organization role assignment (`user_roles` scoped by `organization_id`). The product default is one personal workspace per user; invite flows may add a user to an existing organization.
- **Every portfolio belongs to exactly one organization.** `portfolios.organization_id` is required and FK-constrained to `organizations.id`. Holdings, risk calculations, simulation results/jobs, risk history, and risk limits also carry `organization_id` and are organization-scoped.
- **Every query is scoped by the caller's organization.** The organization scope comes from the authenticated principal (JWT `organization_id` claim), resolved server-side through `ICurrentUser`/`ITenantContext`. It is never accepted from request body/query/path for tenant selection.

## How organization scope is resolved

| Layer | Mechanism |
|---|---|
| Authentication | JWT contains `sub` (user id), `organization_id`, `security_stamp`, `session_id` (`sid`). |
| Request identity | `CurrentUser` reads claims only (`organization_id`/`org_id`/`tenant_id` claim fallback). No client body/header tenant selection. |
| Tenant context | `TenantContext.OrganizationId` returns the claim-derived org; throws if missing. System context exists only for explicit server-side bootstrap flows (`BeginSystemContext(reason)`) such as registration. |
| Authorization | `ISessionValidator` validates user active + membership active + organization active + session/token family active. `PermissionService` checks membership before returning permissions/roles. |
| Data access | EF Core global query filters on tenant-owned entities (`_tenantContext.IsSystemContext || e.OrganizationId == _tenantContext.OrganizationId`). Repositories also pass organization id explicitly (`FindAsync(id, organizationId)`). |
| Controllers | Controllers do not accept `organizationId`/`userId` for tenant selection. `AuthController.Me` returns organization id as output convenience only. |

## Endpoint trust audit (client-supplied tenant/user)

| Endpoint family | Client-supplied org/user trusted? | Result |
|---|---|---|
| `POST /api/v1/auth/register` | No. Body accepts `email,password,organizationName,inviteToken` only. | Safe. |
| `POST /api/v1/auth/login|refresh|logout` | No. Identity from credentials/cookie/current session. | Safe. |
| `GET /api/v1/auth/me` | No. Uses `currentUser.UserId/OrganizationId` from JWT. | Safe. |
| `/api/v1/portfolios*` | No. Uses `RequirePermissionAsync` -> tenant context + permission service; repo filters by org. | Safe. |
| `/api/v1/risk/*`, `/api/v1/simulation/*` | Portfolio id may be supplied as resource id; service/repo must resolve resource inside caller org. No org id accepted. | Safe by design; covered by isolation tests. |
| Risk history/limits/simulation job endpoints | Resource ids only; org from principal. | Safe by design; covered by isolation tests. |

**Rule:** any endpoint that accepts an organization/user identifier from the client must treat it as untrusted and reject or ignore it for authorization. Tenant scope is always derived from the authenticated principal.

## Registration-to-workspace flow

### Open
1. Validate password policy.
2. Begin DB transaction + system context (bootstrap only).
3. Reject duplicate normalized email (anti-enumeration response).
4. Create `User` (active).
5. Create `Organization` personal workspace (`"<name>'s Workspace"` / provided name fallback).
6. Create active `OrganizationMember` (user, org).
7. Ensure system roles/permissions exist; assign `OrganizationOwner` in that org.
8. Write audit records (org created, member added, role assigned, user registered).
9. Issue session (refresh token + access token carrying org/roles/permissions/session).
10. Commit. Any failure rolls back the whole provisioning.

### InviteOnly
1. Same validation/transaction.
2. Require a valid, unexpired, unused invite token matching the invited email (or org invite as configured).
3. Provision either a new personal workspace or membership in the inviting organization (the selected flow is documented by the implementation; default for personal platform accounts is personal workspace unless invite is explicitly org-scoped).
4. Mark invite used atomically.
5. Commit.

### Closed
- Registration endpoint returns `registration_closed` (403). No user/org/session is created.

## Role matrix

| Role | Scope | Capabilities |
|---|---|---|
| `OrganizationOwner` | Own organization | Full control: manage members/roles/invites, portfolios, holdings, risk/simulation, limits, history, audit read. |
| `OrganizationAdmin` | Own organization | Full control of org resources (same permission set as owner by default), cannot remove last owner. |
| `Member` | Own organization | Read org/portfolio/risk data; write portfolios/holdings; run risk/simulation; no member/role administration. |
| `Auditor` | Own organization | Read-only audit/org/user/role visibility as assigned. |
| Platform admin (future) | Cross-org, explicit only | Not implicit. Requires explicit platform-level grant and audited access path. No cross-workspace visibility by default. |

## Isolation guarantees

- DB query filters enforce org scope for tenant-owned entities.
- Repository methods require `organizationId` and filter by it.
- Service layer requires authenticated user + tenant + permission before data access.
- Resource IDs from other tenants resolve as not found/forbidden and never return data.
- List endpoints return only rows for the caller organization.
- Audit records include organization and actor.

## Security baseline

- No credentials/tokens in source; secrets via env vars.
- JWT signing key from configuration/env; access tokens short-lived; refresh tokens hashed, rotated, revocable.
- Rate limiting on login/register/refresh.
- Password policy enforced server-side.
- ProblemDetails errors; no stack traces/provider details leaked.
- Auth/session failures are audited without PII/secrets.
