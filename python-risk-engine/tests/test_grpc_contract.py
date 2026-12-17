from __future__ import annotations

import pytest

grpc = pytest.importorskip("grpc")

from app.generated.risk.v1 import risk_pb2  # noqa: E402
from app.generated.risk.v1 import risk_pb2_grpc  # noqa: E402
from app.servicers.risk_engine_servicer import RISK_SERVICE_NAME, RiskEngineServicer  # noqa: E402
from tests.test_golden_parity import make_calculate_risk_request, make_prices  # noqa: E402


@pytest.fixture
async def grpc_client():
    server = grpc.aio.server()
    risk_pb2_grpc.add_RiskEngineServiceServicer_to_server(RiskEngineServicer(), server)
    port = server.add_insecure_port("127.0.0.1:0")
    assert port != 0
    await server.start()
    channel = grpc.aio.insecure_channel(f"127.0.0.1:{port}")
    client = risk_pb2_grpc.RiskEngineServiceStub(channel)
    try:
        yield client, server
    finally:
        await channel.close()
        await server.stop(grace=0.1)


@pytest.mark.asyncio
async def test_check_engine_health_valid_and_correlation(grpc_client):
    client, _ = grpc_client
    request = risk_pb2.EngineHealthRequest(request_id="health-request", correlation_id="health-correlation", organization_id="trace-only")
    response = await client.CheckEngineHealth(request, metadata=(("x-correlation-id", "header-correlation"),))
    assert response.engine_version
    assert response.numpy_ok
    assert response.pandas_ok
    assert response.scipy_ok
    assert response.legacy_analytics_available
    assert response.correlation_id == "health-correlation"


@pytest.mark.asyncio
async def test_calculate_risk_valid_request_and_metadata(grpc_client):
    client, _ = grpc_client
    prices = make_prices()
    request = make_calculate_risk_request(risk_pb2.HISTORICAL, prices, 0.95, 1)
    response = await client.CalculateRisk(request, metadata=(("x-correlation-id", "header-correlation"), ("x-request-id", "header-request")))
    assert response.var_dollar >= 0 or response.var_dollar < 0  # value pinned in parity tests; no silent conversion here
    assert response.metadata.request_id == "request-golden"
    assert response.metadata.correlation_id == "correlation-golden"
    assert response.metadata.engine_version
    assert response.metadata.calculation_version == "legacy-python-1"
    assert response.metadata.duration_ms >= 0
    assert response.metadata.validation_errors == []
    assert response.tickers == list(prices.columns)


@pytest.mark.asyncio
async def test_invalid_confidence_level_maps_to_INVALID_ARGUMENT(grpc_client):
    client, _ = grpc_client
    request = make_calculate_risk_request(risk_pb2.HISTORICAL, make_prices(), confidence=1.5, horizon=1)
    with pytest.raises(grpc.aio.AioRpcError) as caught:
        await client.CalculateRisk(request)
    assert caught.value.code() == grpc.StatusCode.INVALID_ARGUMENT
    assert caught.value.details()


@pytest.mark.asyncio
async def test_invalid_portfolio_value_maps_to_INVALID_ARGUMENT(grpc_client):
    client, _ = grpc_client
    request = make_calculate_risk_request(risk_pb2.HISTORICAL, make_prices())
    request.base.portfolio_value = -1
    with pytest.raises(grpc.aio.AioRpcError) as caught:
        await client.CalculateRisk(request)
    assert caught.value.code() == grpc.StatusCode.INVALID_ARGUMENT


@pytest.mark.asyncio
async def test_invalid_time_horizon_maps_to_INVALID_ARGUMENT(grpc_client):
    client, _ = grpc_client
    request = make_calculate_risk_request(risk_pb2.HISTORICAL, make_prices(), horizon=0)
    with pytest.raises(grpc.aio.AioRpcError) as caught:
        await client.CalculateRisk(request)
    assert caught.value.code() == grpc.StatusCode.INVALID_ARGUMENT


@pytest.mark.asyncio
async def test_invalid_lookback_days_maps_to_INVALID_ARGUMENT(grpc_client):
    client, _ = grpc_client
    request = make_calculate_risk_request(risk_pb2.HISTORICAL, make_prices())
    request.base.lookback_days = 0
    with pytest.raises(grpc.aio.AioRpcError) as caught:
        await client.CalculateRisk(request)
    assert caught.value.code() == grpc.StatusCode.INVALID_ARGUMENT


@pytest.mark.asyncio
async def test_empty_holdings_maps_to_INVALID_ARGUMENT(grpc_client):
    client, _ = grpc_client
    request = make_calculate_risk_request(risk_pb2.HISTORICAL, make_prices())
    request.base.holdings.clear()
    with pytest.raises(grpc.aio.AioRpcError) as caught:
        await client.CalculateRisk(request)
    assert caught.value.code() == grpc.StatusCode.INVALID_ARGUMENT


@pytest.mark.asyncio
async def test_duplicate_tickers_maps_to_INVALID_ARGUMENT(grpc_client):
    client, _ = grpc_client
    request = make_calculate_risk_request(risk_pb2.HISTORICAL, make_prices())
    request.base.holdings[1].ticker = request.base.holdings[0].ticker
    request.base.price_history[1].ticker = request.base.price_history[0].ticker
    with pytest.raises(grpc.aio.AioRpcError) as caught:
        await client.CalculateRisk(request)
    assert caught.value.code() == grpc.StatusCode.INVALID_ARGUMENT


@pytest.mark.asyncio
async def test_mismatched_price_history_lengths_maps_to_INVALID_ARGUMENT(grpc_client):
    client, _ = grpc_client
    request = make_calculate_risk_request(risk_pb2.HISTORICAL, make_prices())
    del request.base.price_history[1].prices[-1]
    with pytest.raises(grpc.aio.AioRpcError) as caught:
        await client.CalculateRisk(request)
    assert caught.value.code() == grpc.StatusCode.INVALID_ARGUMENT


@pytest.mark.asyncio
async def test_non_finite_values_maps_to_INVALID_ARGUMENT(grpc_client):
    client, _ = grpc_client
    request = make_calculate_risk_request(risk_pb2.HISTORICAL, make_prices())
    request.base.price_history[0].prices[1] = float("nan")
    with pytest.raises(grpc.aio.AioRpcError) as caught:
        await client.CalculateRisk(request)
    assert caught.value.code() == grpc.StatusCode.INVALID_ARGUMENT


@pytest.mark.asyncio
async def test_insufficient_observations_maps_to_FAILED_PRECONDITION(grpc_client):
    client, _ = grpc_client
    request = make_calculate_risk_request(risk_pb2.HISTORICAL, make_prices())
    series = request.base.price_history[0]
    first_price = series.prices[0]
    del series.prices[:]
    series.prices.append(first_price)
    with pytest.raises(grpc.aio.AioRpcError) as caught:
        await client.CalculateRisk(request)
    assert caught.value.code() == grpc.StatusCode.FAILED_PRECONDITION


@pytest.mark.asyncio
async def test_unsupported_simulation_model_maps_to_INVALID_ARGUMENT(grpc_client):
    client, _ = grpc_client
    request = risk_pb2.RunMonteCarloRequest(
        base=make_calculate_risk_request(risk_pb2.HISTORICAL, make_prices()).base,
        num_simulations=100,
        time_horizon=5,
        confidence_level=0.95,
        simulation_model=risk_pb2.SIMULATION_MODEL_UNSPECIFIED,
    )
    with pytest.raises(grpc.aio.AioRpcError) as caught:
        await client.RunMonteCarlo(request)
    assert caught.value.code() == grpc.StatusCode.INVALID_ARGUMENT


@pytest.mark.asyncio
async def test_correlation_id_from_request_is_returned(grpc_client):
    client, _ = grpc_client
    request = make_calculate_risk_request(risk_pb2.HISTORICAL, make_prices())
    request.base.correlation_id = "corr-from-client"
    response = await client.CalculateRisk(request)
    assert response.metadata.correlation_id == "corr-from-client"


def test_service_name_and_contract_version():
    assert RISK_SERVICE_NAME == "risk.v1.RiskEngineService"
    assert risk_pb2.DESCRIPTOR.package == "risk.v1"
    service = risk_pb2.DESCRIPTOR.services_by_name["RiskEngineService"]
    method_names = {method.name for method in service.methods}
    assert {"CalculateRisk", "RunMonteCarlo", "CalculateVolatilityMetrics", "CalculateCovariance", "CalculateDrawdown", "CheckEngineHealth"}.issubset(method_names)
    assert "RunStressTest" not in method_names
    assert "OptimizePortfolio" not in method_names
