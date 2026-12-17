from __future__ import annotations

import asyncio
import contextlib
import logging
import os
import signal

import grpc
import structlog
from grpc_health.v1 import health, health_pb2, health_pb2_grpc

from app.generated.risk.v1 import risk_pb2
from app.generated.risk.v1 import risk_pb2_grpc
from app.servicers.risk_engine_servicer import RISK_SERVICE_NAME, RiskEngineServicer

logger = structlog.get_logger("portfolio_risk.grpc_server")

SERVICE_NAMES = (
    "",
    RISK_SERVICE_NAME,
    "grpc.health.v1.Health",
)


def _env_bool(name: str, default: bool = False) -> bool:
    raw = os.getenv(name)
    if raw is None:
        return default
    return raw.strip().lower() in {"1", "true", "yes", "on"}


def _configure_logging() -> None:
    level_name = os.getenv("RISK_ENGINE_LOG_LEVEL", "INFO").upper()
    level = getattr(logging, level_name, logging.INFO)
    logging.basicConfig(level=level, format="%(message)s")
    structlog.configure(
        processors=[
            structlog.processors.TimeStamper(fmt="iso", utc=True),
            structlog.processors.add_log_level,
            structlog.processors.StackInfoRenderer(),
            structlog.processors.format_exc_info,
            structlog.processors.JSONRenderer(),
        ],
        wrapper_class=structlog.make_filtering_bound_logger(level),
        logger_factory=structlog.PrintLoggerFactory(),
    )


async def serve() -> None:
    _configure_logging()
    port = int(os.getenv("RISK_ENGINE_GRPC_PORT", "50051"))
    host = os.getenv("RISK_ENGINE_BIND_HOST", "0.0.0.0")  # restrict network exposure in deployment
    max_recv = int(os.getenv("RISK_ENGINE_MAX_RECEIVE_MESSAGE_BYTES", str(8 * 1024 * 1024)))
    server = grpc.aio.server(options=[("grpc.max_receive_message_length", max_recv)])

    risk_pb2_grpc.add_RiskEngineServiceServicer_to_server(RiskEngineServicer(), server)
    _ = risk_pb2  # generated contract loaded; version check happens at import time.

    health_servicer = health.HealthServicer()
    health_pb2_grpc.add_HealthServicer_to_server(health_servicer, server)
    health_servicer.set("", health_pb2.HealthCheckResponse.SERVING)
    health_servicer.set(RISK_SERVICE_NAME, health_pb2.HealthCheckResponse.SERVING)

    if _env_bool("RISK_ENGINE_ENABLE_REFLECTION", default=False):
        try:
            from grpc_reflection.v1alpha import reflection  # noqa: PLC0415

            reflection.enable_server_reflection(SERVICE_NAMES, server)
            logger.info("grpc_reflection_enabled")
        except ImportError:
            logger.warning("grpc_reflection_unavailable")

    bind_address = f"{host}:{port}"
    bound_port = server.add_insecure_port(bind_address)
    if bound_port == 0:
        raise RuntimeError(f"failed to bind gRPC server on {bind_address}")

    await server.start()
    logger.info("risk_engine_started", bind_address=bind_address, transport="insecure-internal; restrict network access")

    stop_event = asyncio.Event()

    def request_stop() -> None:
        stop_event.set()

    loop = asyncio.get_running_loop()
    for signame in ("SIGINT", "SIGTERM"):
        sig = getattr(signal, signame, None)
        if sig is None:
            continue
        with contextlib.suppress(NotImplementedError, RuntimeError):
            loop.add_signal_handler(sig, request_stop)

    grace_seconds = float(os.getenv("RISK_ENGINE_SHUTDOWN_GRACE_SECONDS", "5"))
    try:
        stop_wait = asyncio.create_task(stop_event.wait())
        termination_wait = asyncio.create_task(server.wait_for_termination())
        try:
            await asyncio.wait(
                {stop_wait, termination_wait},
                return_when=asyncio.FIRST_COMPLETED,
            )
        finally:
            for task in (stop_wait, termination_wait):
                task.cancel()
            for task in (stop_wait, termination_wait):
                with contextlib.suppress(asyncio.CancelledError):
                    await task
    finally:
        logger.info("risk_engine_stopping")
        await server.stop(grace_seconds)


def main() -> None:
    asyncio.run(serve())


if __name__ == "__main__":
    main()
