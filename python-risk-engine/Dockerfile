# syntax=docker/dockerfile:1

FROM python:3.12-slim AS base
ENV PYTHONDONTWRITEBYTECODE=1 \
    PYTHONUNBUFFERED=1 \
    PIP_NO_CACHE_DIR=1 \
    PIP_DISABLE_PIP_VERSION_CHECK=1
WORKDIR /app

FROM base AS deps
COPY python-risk-engine/requirements.txt /tmp/requirements.txt
RUN pip install --upgrade pip && pip install -r /tmp/requirements.txt

FROM base AS final
RUN groupadd --gid 1000 risk && useradd --uid 1000 --gid risk --create-home risk

# Build context must be repository root.
COPY --chown=risk:risk backend/app/__init__.py backend/app/__init__.py
COPY --chown=risk:risk backend/app/analytics backend/app/analytics
COPY --chown=risk:risk python-risk-engine/app python-risk-engine/app
COPY --chown=risk:risk contracts contracts

# The adapter appends /app/backend/app to app.__path__ at runtime.
COPY --from=deps /usr/local/lib/python3.12/site-packages /usr/local/lib/python3.12/site-packages
COPY --from=deps /usr/local/bin /usr/local/bin

ENV RISK_ENGINE_GRPC_PORT=50051 \
    RISK_ENGINE_LOG_LEVEL=INFO \
    RISK_ENGINE_ENVIRONMENT=production \
    RISK_ENGINE_ENABLE_REFLECTION=false \
    RISK_ENGINE_BIND_HOST=0.0.0.0 \
    PYTHONPATH=/app/python-risk-engine

USER risk
EXPOSE 50051

HEALTHCHECK --interval=30s --timeout=5s --start-period=10s --retries=3 \
    CMD python -c "import grpc; from grpc_health.v1 import health_pb2, health_pb2_grpc; c=grpc.insecure_channel('localhost:50051'); r=health_pb2_grpc.HealthStub(c).Check(health_pb2.HealthCheckRequest(service='risk.v1.RiskEngineService'), timeout=3); exit(0 if r.status == health_pb2.HealthCheckResponse.SERVING else 1)" || exit 1

CMD ["python", "-m", "app.grpc_server"]
