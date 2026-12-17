START TRANSACTION;
CREATE TABLE risk_history (
    id uuid NOT NULL,
    organization_id uuid NOT NULL,
    portfolio_id uuid,
    initiating_user_id uuid NOT NULL,
    request_id uuid NOT NULL,
    source_risk_calculation_id uuid NOT NULL,
    source_simulation_result_id uuid,
    calculation_type character varying(64) NOT NULL,
    method character varying(64) NOT NULL,
    status character varying(32) NOT NULL,
    request_snapshot_json jsonb NOT NULL,
    request_snapshot_hash character varying(128) NOT NULL,
    result_snapshot_json jsonb NOT NULL,
    calculation_version character varying(128) NOT NULL,
    engine_version character varying(128) NOT NULL,
    simulation_model character varying(128) NOT NULL,
    market_data_source character varying(128) NOT NULL,
    market_data_as_of_reference character varying(256) NOT NULL,
    market_data_is_synthetic boolean NOT NULL,
    random_seed integer,
    actual_random_seed integer,
    duration_ms integer NOT NULL,
    warnings_json jsonb NOT NULL,
    validation_errors_json jsonb NOT NULL,
    correlation_id character varying(128) NOT NULL,
    trace_id character varying(128) NOT NULL,
    trace_context jsonb NOT NULL,
    trace_parent character varying(256),
    trace_state character varying(256),
    created_at_utc timestamp with time zone NOT NULL,
    completed_at_utc timestamp with time zone NOT NULL,
    CONSTRAINT "PK_risk_history" PRIMARY KEY (id),
    CONSTRAINT "FK_risk_history_organizations_OrganizationId" FOREIGN KEY (organization_id) REFERENCES organizations ("Id") ON DELETE RESTRICT,
    CONSTRAINT "FK_risk_history_portfolios_PortfolioId" FOREIGN KEY (portfolio_id) REFERENCES portfolios (id) ON DELETE RESTRICT,
    CONSTRAINT "FK_risk_history_risk_calculations_SourceRiskCalculationId" FOREIGN KEY (source_risk_calculation_id) REFERENCES risk_calculations (id) ON DELETE RESTRICT
);

CREATE TABLE risk_limit_breaches (
    id uuid NOT NULL,
    organization_id uuid NOT NULL,
    portfolio_id uuid NOT NULL,
    risk_limit_id uuid NOT NULL,
    risk_history_id uuid NOT NULL,
    source_risk_calculation_id uuid NOT NULL,
    request_id uuid NOT NULL,
    initiating_user_id uuid NOT NULL,
    limit_name character varying(128) NOT NULL,
    limit_type character varying(32) NOT NULL,
    metric character varying(128) NOT NULL,
    actual_value numeric(18,8) NOT NULL,
    threshold numeric(18,8) NOT NULL,
    comparison_operator character varying(32) NOT NULL,
    severity character varying(32) NOT NULL,
    scope character varying(32) NOT NULL,
    calculation_type character varying(64) NOT NULL,
    method character varying(64) NOT NULL,
    safe_message character varying(512) NOT NULL,
    failure_code character varying(128) NOT NULL,
    correlation_id character varying(128) NOT NULL,
    trace_id character varying(128) NOT NULL,
    trace_context jsonb NOT NULL,
    trace_parent character varying(256),
    trace_state character varying(256),
    idempotency_key character varying(256) NOT NULL,
    occurred_at_utc timestamp with time zone NOT NULL,
    created_at_utc timestamp with time zone NOT NULL,
    CONSTRAINT "PK_risk_limit_breaches" PRIMARY KEY (id),
    CONSTRAINT "FK_risk_limit_breaches_organizations_OrganizationId" FOREIGN KEY (organization_id) REFERENCES organizations ("Id") ON DELETE RESTRICT,
    CONSTRAINT "FK_risk_limit_breaches_portfolios_PortfolioId" FOREIGN KEY (portfolio_id) REFERENCES portfolios (id) ON DELETE RESTRICT
);

CREATE TABLE risk_limits (
    id uuid NOT NULL,
    organization_id uuid NOT NULL,
    portfolio_id uuid,
    scope character varying(32) NOT NULL,
    name character varying(128) NOT NULL,
    limit_type character varying(32) NOT NULL,
    metric character varying(128) NOT NULL,
    threshold numeric(18,8) NOT NULL,
    comparison_operator character varying(32) NOT NULL,
    severity character varying(32) NOT NULL,
    enabled boolean NOT NULL,
    effective_from_utc timestamp with time zone NOT NULL,
    effective_to_utc timestamp with time zone,
    description character varying(512) NOT NULL,
    created_by_user_id uuid NOT NULL,
    created_at_utc timestamp with time zone NOT NULL,
    updated_at_utc timestamp with time zone NOT NULL,
    CONSTRAINT "PK_risk_limits" PRIMARY KEY (id),
    CONSTRAINT "FK_risk_limits_organizations_OrganizationId" FOREIGN KEY (organization_id) REFERENCES organizations ("Id") ON DELETE RESTRICT,
    CONSTRAINT "FK_risk_limits_portfolios_PortfolioId" FOREIGN KEY (portfolio_id) REFERENCES portfolios (id) ON DELETE RESTRICT
);

CREATE INDEX "IX_risk_history_CompletedAtUtc" ON risk_history (completed_at_utc);

CREATE INDEX "IX_risk_history_OrganizationId_PortfolioId_CalculationType" ON risk_history (organization_id, portfolio_id, calculation_type);

CREATE INDEX "IX_risk_history_OrganizationId_PortfolioId_CorrelationId" ON risk_history (organization_id, portfolio_id, correlation_id);

CREATE INDEX "IX_risk_history_OrganizationId_PortfolioId_CreatedAtUtc" ON risk_history (organization_id, portfolio_id, created_at_utc);

CREATE INDEX "IX_risk_history_OrganizationId_PortfolioId_Method" ON risk_history (organization_id, portfolio_id, method);

CREATE INDEX "IX_risk_history_OrganizationId_PortfolioId_RequestId" ON risk_history (organization_id, portfolio_id, request_id);

CREATE INDEX "IX_risk_history_OrganizationId_PortfolioId_Status" ON risk_history (organization_id, portfolio_id, status);

CREATE UNIQUE INDEX "IX_risk_history_OrganizationId_SourceRiskCalculationId_CalculationType" ON risk_history (organization_id, source_risk_calculation_id, calculation_type);

CREATE INDEX "IX_risk_history_portfolio_id" ON risk_history (portfolio_id);

CREATE INDEX "IX_risk_history_source_risk_calculation_id" ON risk_history (source_risk_calculation_id);

CREATE INDEX "IX_risk_limit_breaches_OrganizationId_CorrelationId" ON risk_limit_breaches (organization_id, correlation_id);

CREATE UNIQUE INDEX "IX_risk_limit_breaches_OrganizationId_IdempotencyKey" ON risk_limit_breaches (organization_id, idempotency_key);

CREATE INDEX "IX_risk_limit_breaches_OrganizationId_PortfolioId_OccurredAtUtc" ON risk_limit_breaches (organization_id, portfolio_id, occurred_at_utc);

CREATE INDEX "IX_risk_limit_breaches_OrganizationId_PortfolioId_Severity" ON risk_limit_breaches (organization_id, portfolio_id, severity);

CREATE INDEX "IX_risk_limit_breaches_OrganizationId_RiskLimitId" ON risk_limit_breaches (organization_id, risk_limit_id);

CREATE INDEX "IX_risk_limit_breaches_portfolio_id" ON risk_limit_breaches (portfolio_id);

CREATE INDEX "IX_risk_limit_breaches_RequestId" ON risk_limit_breaches (request_id);

CREATE INDEX "IX_risk_limit_breaches_RiskHistoryId" ON risk_limit_breaches (risk_history_id);

CREATE INDEX "IX_risk_limit_breaches_SourceRiskCalculationId" ON risk_limit_breaches (source_risk_calculation_id);

CREATE INDEX "IX_risk_limits_EffectiveFromUtc" ON risk_limits (effective_from_utc);

CREATE INDEX "IX_risk_limits_EffectiveToUtc" ON risk_limits (effective_to_utc);

CREATE INDEX "IX_risk_limits_OrganizationId" ON risk_limits (organization_id);

CREATE INDEX "IX_risk_limits_OrganizationId_Enabled" ON risk_limits (organization_id, enabled);

CREATE INDEX "IX_risk_limits_OrganizationId_PortfolioId" ON risk_limits (organization_id, portfolio_id);

CREATE UNIQUE INDEX "IX_risk_limits_OrganizationId_PortfolioId_Name" ON risk_limits (organization_id, portfolio_id, name);

CREATE INDEX "IX_risk_limits_portfolio_id" ON risk_limits (portfolio_id);

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261209120248_AddPhase4eRiskHistoryLimitsMonitoring', '10.0.15');

COMMIT;

