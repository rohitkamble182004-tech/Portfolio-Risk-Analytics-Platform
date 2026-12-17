START TRANSACTION;
DROP TABLE risk_history;

DROP TABLE risk_limit_breaches;

DROP TABLE risk_limits;

DELETE FROM "__EFMigrationsHistory"
WHERE "MigrationId" = '20261209120248_AddPhase4eRiskHistoryLimitsMonitoring';

COMMIT;

