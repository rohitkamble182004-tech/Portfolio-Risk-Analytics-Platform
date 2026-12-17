from __future__ import annotations

import grpc
import pytest

from app.generated.risk.v1 import risk_pb2, risk_pb2_grpc
from app.servicers.risk_engine_servicer import RiskEngineServicer


@pytest.fixture()
async def grpc_stub():
    server = grpc.aio.server()
    risk_pb2_grpc.add_RiskEngineServiceServicer_to_server(RiskEngineServicer(), server)
    port = server.add_insecure_port("127.0.0.1:0")
    await server.start()
    channel = grpc.aio.insecure_channel(f"127.0.0.1:{port}")
    stub = risk_pb2_grpc.RiskEngineServiceStub(channel)
    try:
        yield stub
    finally:
        await channel.close()
        await server.stop(grace=0)


@pytest.mark.asyncio
async def test_calculate_advanced_risk_returns_traceable_metrics(grpc_stub):
    request = risk_pb2.AdvancedRiskRequest(
        request_id="req-1",
        correlation_id="corr-1",
        portfolio_id="p1",
        window="1M",
        frequency="daily",
        confidence=0.95,
        benchmark="SPY",
        base_currency="USD",
        risk_free_rate=0.02,
        horizon_days=1,
        missing_data_policy="REJECT",
        monte_carlo_seed=42,
        monte_carlo_paths=5000,
        data_source="fixture",
        methodology="m4-quant-v1",
        instruments=[
            risk_pb2.AdvancedInstrument(symbol="AAPL", currency="USD", asset_class="EQUITY",
                                        prices=[100, 102, 101, 103, 105, 104, 106, 108, 107, 109],
                                        timestamps=[f"2024-01-{i+1:02d}" for i in range(10)]),
            risk_pb2.AdvancedInstrument(symbol="SPY", currency="USD", asset_class="ETF",
                                        prices=[400, 402, 401, 403, 404, 403, 405, 406, 405, 407],
                                        timestamps=[f"2024-01-{i+1:02d}" for i in range(10)]),
        ],
    )
    response = await grpc_stub.CalculateAdvancedRisk(request)

    assert response.correlation_id == "corr-1"
    assert response.request_id == "req-1"
    assert response.methodology == "m4-quant-v1"
    assert response.source == "fixture"
    assert response.data_window_start.startswith("2024-01-01")
    names = [m.name for m in response.metrics]
    # core metrics present
    for expected in ["return_annualized", "volatility_annualized", "sharpe_ratio", "sortino_ratio",
                     "max_drawdown", "beta", "alpha", "tracking_error", "information_ratio",
                     "var_historical_95", "var_parametric_95", "var_monte_carlo_95",
                     "cvar_historical_95", "cvar_parametric_95", "cvar_monte_carlo_95",
                     "correlation_matrix", "covariance_matrix", "concentration_hhi"]:
        assert expected in names
    # traceability
    m = next(x for x in response.metrics if x.name == "volatility_annualized")
    assert m.status == "ok"
    assert m.method
    assert len(m.inputs_hash) == 64
    assert m.currency == "USD"
    assert m.frequency == "daily"
    assert m.annualization == "daily:252"


@pytest.mark.asyncio
async def test_calculate_advanced_risk_insufficient_data_maps_failed_precondition(grpc_stub):
    request = risk_pb2.AdvancedRiskRequest(
        portfolio_id="p1",
        base_currency="USD",
        frequency="daily",
        confidence=0.95,
        horizon_days=1,
        data_source="fixture",
        instruments=[risk_pb2.AdvancedInstrument(symbol="A", currency="USD", prices=[100.0], timestamps=["2024-01-01"])],
    )
    with pytest.raises(grpc.aio.AioRpcError) as exc:
        await grpc_stub.CalculateAdvancedRisk(request)
    assert exc.value.code() == grpc.StatusCode.FAILED_PRECONDITION
