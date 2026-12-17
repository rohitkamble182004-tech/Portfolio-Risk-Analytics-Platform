START TRANSACTION;
DROP TABLE simulation_results;

DROP TABLE risk_calculations;

DELETE FROM "__EFMigrationsHistory"
WHERE "MigrationId" = '20261208111809_AddRiskCalculationTraceability';

COMMIT;

