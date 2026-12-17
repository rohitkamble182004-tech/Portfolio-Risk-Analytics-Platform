START TRANSACTION;
ALTER TABLE portfolios ADD organization_id uuid;

ALTER TABLE holdings ADD organization_id uuid;

INSERT INTO organizations ("Id", "Name", "Slug", "IsActive", "CreatedAtUtc", "UpdatedAtUtc")
SELECT '00000000-0000-0000-0000-000000000001'::uuid, 'Bootstrap Organization', 'bootstrap', TRUE, NOW(), NOW()
WHERE NOT EXISTS (SELECT 1 FROM organizations WHERE "Slug" = 'bootstrap');

UPDATE portfolios
SET organization_id = (
    SELECT "Id" FROM organizations
    WHERE "Slug" = 'bootstrap'
    ORDER BY "CreatedAtUtc", "Id"
    LIMIT 1)
WHERE organization_id IS NULL;

UPDATE holdings holdings
SET organization_id = portfolios.organization_id
FROM portfolios
WHERE holdings.portfolio_id = portfolios.id
  AND holdings.organization_id IS NULL;

ALTER TABLE portfolios ALTER COLUMN organization_id SET NOT NULL;

ALTER TABLE holdings ALTER COLUMN organization_id SET NOT NULL;

CREATE INDEX "IX_portfolios_OrganizationId" ON portfolios (organization_id);

CREATE INDEX "IX_holdings_OrganizationId" ON holdings (organization_id);

CREATE INDEX "IX_holdings_OrganizationId_PortfolioId" ON holdings (organization_id, portfolio_id);

ALTER TABLE holdings ADD CONSTRAINT "FK_holdings_organizations_OrganizationId" FOREIGN KEY (organization_id) REFERENCES organizations ("Id") ON DELETE RESTRICT;

ALTER TABLE portfolios ADD CONSTRAINT "FK_portfolios_organizations_OrganizationId" FOREIGN KEY (organization_id) REFERENCES organizations ("Id") ON DELETE RESTRICT;

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261208092502_AddPortfolioTenantOwnership', '10.0.15');

COMMIT;

