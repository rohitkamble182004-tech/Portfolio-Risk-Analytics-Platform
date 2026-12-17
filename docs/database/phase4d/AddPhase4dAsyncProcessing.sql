START TRANSACTION;
CREATE TABLE outbox_messages (
    id uuid NOT NULL,
    organization_id uuid NOT NULL,
    portfolio_id uuid,
    aggregate_id uuid NOT NULL,
    request_id uuid NOT NULL,
    correlation_id character varying(128) NOT NULL,
    trace_id character varying(128) NOT NULL,
    trace_context jsonb NOT NULL,
    trace_parent character varying(256),
    trace_state character varying(256),
    message_type character varying(128) NOT NULL,
    routing_key character varying(256) NOT NULL,
    schema_version integer NOT NULL,
    payload_json jsonb NOT NULL,
    payload_hash character varying(128) NOT NULL,
    idempotency_key character varying(256) NOT NULL,
    status character varying(32) NOT NULL,
    attempt_count integer NOT NULL,
    next_attempt_at_utc timestamp with time zone NOT NULL,
    published_at_utc timestamp with time zone,
    last_error character varying(512),
    lock_token uuid,
    locked_until_utc timestamp with time zone,
    created_at_utc timestamp with time zone NOT NULL,
    updated_at_utc timestamp with time zone NOT NULL,
    claimed_by character varying(128),
    CONSTRAINT "PK_outbox_messages" PRIMARY KEY (id),
    CONSTRAINT "FK_outbox_messages_organizations_OrganizationId" FOREIGN KEY (organization_id) REFERENCES organizations ("Id") ON DELETE RESTRICT
);

CREATE TABLE simulation_jobs (
    id uuid NOT NULL,
    organization_id uuid NOT NULL,
    portfolio_id uuid NOT NULL,
    request_id uuid NOT NULL,
    initiating_user_id uuid NOT NULL,
    correlation_id character varying(128) NOT NULL,
    trace_id character varying(128) NOT NULL,
    trace_context jsonb NOT NULL,
    trace_parent character varying(256),
    trace_state character varying(256),
    idempotency_key character varying(256) NOT NULL,
    input_snapshot_hash character varying(128) NOT NULL,
    request_payload jsonb NOT NULL,
    status character varying(32) NOT NULL,
    random_seed integer,
    simulation_model character varying(128) NOT NULL,
    calculation_version character varying(128) NOT NULL,
    engine_version character varying(128) NOT NULL,
    result_json jsonb,
    failure_code character varying(128),
    safe_error character varying(512),
    attempt_count integer NOT NULL,
    max_attempts integer NOT NULL,
    created_at_utc timestamp with time zone NOT NULL,
    updated_at_utc timestamp with time zone NOT NULL,
    started_at_utc timestamp with time zone,
    completed_at_utc timestamp with time zone,
    claimed_at_utc timestamp with time zone,
    claimed_by character varying(128),
    claim_token uuid,
    CONSTRAINT "PK_simulation_jobs" PRIMARY KEY (id),
    CONSTRAINT "FK_simulation_jobs_organizations_OrganizationId" FOREIGN KEY (organization_id) REFERENCES organizations ("Id") ON DELETE RESTRICT,
    CONSTRAINT "FK_simulation_jobs_portfolios_PortfolioId" FOREIGN KEY (portfolio_id) REFERENCES portfolios (id) ON DELETE RESTRICT
);

CREATE INDEX "IX_outbox_messages_AggregateId" ON outbox_messages (aggregate_id);

CREATE INDEX "IX_outbox_messages_CorrelationId" ON outbox_messages (correlation_id);

CREATE INDEX "IX_outbox_messages_IdempotencyKey" ON outbox_messages (idempotency_key);

CREATE INDEX "IX_outbox_messages_LockedUntilUtc" ON outbox_messages (locked_until_utc);

CREATE INDEX "IX_outbox_messages_LockToken" ON outbox_messages (lock_token);

CREATE INDEX "IX_outbox_messages_OrganizationId" ON outbox_messages (organization_id);

CREATE INDEX "IX_outbox_messages_OrganizationId_CreatedAtUtc" ON outbox_messages (organization_id, created_at_utc);

CREATE INDEX "IX_outbox_messages_PayloadHash" ON outbox_messages (payload_hash);

CREATE INDEX "IX_outbox_messages_PortfolioId" ON outbox_messages (portfolio_id);

CREATE INDEX "IX_outbox_messages_RequestId" ON outbox_messages (request_id);

CREATE INDEX "IX_outbox_messages_Status" ON outbox_messages (status);

CREATE INDEX "IX_outbox_messages_Status_NextAttemptAtUtc" ON outbox_messages (status, next_attempt_at_utc);

CREATE INDEX "IX_outbox_messages_TraceId" ON outbox_messages (trace_id);

CREATE INDEX "IX_simulation_jobs_ClaimToken" ON simulation_jobs (claim_token);

CREATE INDEX "IX_simulation_jobs_CorrelationId" ON simulation_jobs (correlation_id);

CREATE INDEX "IX_simulation_jobs_InputSnapshotHash" ON simulation_jobs (input_snapshot_hash);

CREATE INDEX "IX_simulation_jobs_OrganizationId" ON simulation_jobs (organization_id);

CREATE INDEX "IX_simulation_jobs_OrganizationId_CreatedAtUtc" ON simulation_jobs (organization_id, created_at_utc);

CREATE UNIQUE INDEX "IX_simulation_jobs_OrganizationId_PortfolioId_IdempotencyKey" ON simulation_jobs (organization_id, portfolio_id, idempotency_key);

CREATE INDEX "IX_simulation_jobs_PortfolioId" ON simulation_jobs (portfolio_id);

CREATE UNIQUE INDEX "IX_simulation_jobs_RequestId" ON simulation_jobs (request_id);

CREATE INDEX "IX_simulation_jobs_Status" ON simulation_jobs (status);

CREATE INDEX "IX_simulation_jobs_Status_UpdatedAtUtc" ON simulation_jobs (status, updated_at_utc);

CREATE INDEX "IX_simulation_jobs_TraceId" ON simulation_jobs (trace_id);

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261209062208_AddPhase4dAsyncProcessing', '10.0.15');

COMMIT;

