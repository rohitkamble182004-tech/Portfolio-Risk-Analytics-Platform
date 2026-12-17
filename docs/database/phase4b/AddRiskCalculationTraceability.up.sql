START TRANSACTION;
CREATE TABLE risk_calculations (
    id uuid NOT NULL,
    organization_id uuid NOT NULL,
    portfolio_id uuid,
    request_id uuid NOT NULL,
    correlation_id character varying(128) NOT NULL,
    trace_id character varying(128) NOT NULL,
    calculation_type character varying(64) NOT NULL,
    method character varying(64) NOT NULL,
    status character varying(32) NOT NULL,
    calculation_version character varying(128) NOT NULL,
    engine_version character varying(128) NOT NULL,
    simulation_model character varying(128) NOT NULL,
    input_snapshot_json jsonb NOT NULL,
    input_snapshot_hash character varying(128) NOT NULL,
    holdings_weights_snapshot_json jsonb NOT NULL,
    market_data_source character varying(128) NOT NULL,
    market_data_as_of_reference character varying(256) NOT NULL,
    market_data_is_synthetic boolean NOT NULL,
    confidence_level numeric(18,8) NOT NULL,
    time_horizon integer NOT NULL,
    lookback_days integer NOT NULL,
    portfolio_value numeric(18,4) NOT NULL,
    risk_free_rate numeric(18,8) NOT NULL,
    minimum_acceptable_return numeric(18,8) NOT NULL,
    random_seed integer,
    result_json jsonb,
    warnings_json jsonb NOT NULL,
    validation_errors_json jsonb NOT NULL,
    duration_ms integer NOT NULL,
    initiating_user_id uuid NOT NULL,
    created_at_utc timestamp with time zone NOT NULL,
    completed_at_utc timestamp with time zone,
    failure_code character varying(128),
    safe_error character varying(512),
    CONSTRAINT "PK_risk_calculations" PRIMARY KEY (id),
    CONSTRAINT "FK_risk_calculations_organizations_OrganizationId" FOREIGN KEY (organization_id) REFERENCES organizations ("Id") ON DELETE RESTRICT,
    CONSTRAINT "FK_risk_calculations_portfolios_PortfolioId" FOREIGN KEY (portfolio_id) REFERENCES portfolios (id) ON DELETE CASCADE
);

CREATE TABLE simulation_results (
    id uuid NOT NULL,
    risk_calculation_id uuid NOT NULL,
    organization_id uuid NOT NULL,
    num_simulations integer NOT NULL,
    time_horizon integer NOT NULL,
    initial_value numeric(18,4) NOT NULL,
    final_values_json jsonb NOT NULL,
    var_dollar numeric(18,4) NOT NULL,
    cvar_dollar numeric(18,4) NOT NULL,
    probability_of_loss numeric(18,8) NOT NULL,
    expected_final_value numeric(18,4) NOT NULL,
    paths_sample_json jsonb NOT NULL,
    actual_random_seed integer NOT NULL,
    created_at_utc timestamp with time zone NOT NULL,
    CONSTRAINT "PK_simulation_results" PRIMARY KEY (id),
    CONSTRAINT "FK_simulation_results_organizations_OrganizationId" FOREIGN KEY (organization_id) REFERENCES organizations ("Id") ON DELETE RESTRICT,
    CONSTRAINT "FK_simulation_results_risk_calculations_RiskCalculationId" FOREIGN KEY (risk_calculation_id) REFERENCES risk_calculations (id) ON DELETE CASCADE
);

CREATE INDEX "IX_risk_calculations_CreatedAtUtc" ON risk_calculations (created_at_utc);

CREATE INDEX "IX_risk_calculations_InputSnapshotHash" ON risk_calculations (input_snapshot_hash);

CREATE INDEX "IX_risk_calculations_OrganizationId" ON risk_calculations (organization_id);

CREATE INDEX "IX_risk_calculations_OrganizationId_CreatedAtUtc" ON risk_calculations (organization_id, created_at_utc);

CREATE INDEX "IX_risk_calculations_PortfolioId" ON risk_calculations (portfolio_id);

CREATE UNIQUE INDEX "IX_risk_calculations_RequestId" ON risk_calculations (request_id);

CREATE INDEX "IX_simulation_results_OrganizationId" ON simulation_results (organization_id);

CREATE INDEX "IX_simulation_results_OrganizationId_CreatedAtUtc" ON simulation_results (organization_id, created_at_utc);

CREATE UNIQUE INDEX "IX_simulation_results_RiskCalculationId" ON simulation_results (risk_calculation_id);

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261208111809_AddRiskCalculationTraceability', '10.0.15');

COMMIT;

