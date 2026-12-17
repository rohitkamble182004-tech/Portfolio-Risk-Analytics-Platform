START TRANSACTION;
ALTER TABLE holdings DROP CONSTRAINT "FK_holdings_organizations_OrganizationId";

ALTER TABLE portfolios DROP CONSTRAINT "FK_portfolios_organizations_OrganizationId";

DROP INDEX "IX_portfolios_OrganizationId";

DROP INDEX "IX_holdings_OrganizationId";

DROP INDEX "IX_holdings_OrganizationId_PortfolioId";

ALTER TABLE holdings DROP COLUMN organization_id;

ALTER TABLE portfolios DROP COLUMN organization_id;

DELETE FROM "__EFMigrationsHistory"
WHERE "MigrationId" = '20261208092502_AddPortfolioTenantOwnership';

COMMIT;

