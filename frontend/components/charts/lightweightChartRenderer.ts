import {
  CandlestickData,
  createChart,
  CrosshairMode,
  HistogramData,
  IChartApi,
  ISeriesApi,
  UTCTimestamp,
} from "lightweight-charts";
import { MarketCandle } from "../../services/marketApi";

export interface ICandleChartRenderer {
  setData(candles: MarketCandle[]): void;
  destroy(): void;
}

/** Thin wrapper around lightweight-charts: candlestick + volume histogram + crosshair/zoom. */
export class LightweightChartRenderer implements ICandleChartRenderer {
  private chart: IChartApi;
  private candles: ISeriesApi<"Candlestick">;
  private volume: ISeriesApi<"Histogram">;

  constructor(container: HTMLElement) {
    this.chart = createChart(container, {
      layout: { background: { color: "#0b1020" }, textColor: "#cbd5e1" },
      grid: { vertLines: { color: "#1e293b" }, horzLines: { color: "#1e293b" } },
      crosshair: { mode: CrosshairMode.Normal },
      rightPriceScale: { borderColor: "#334155" },
      timeScale: { borderColor: "#334155", timeVisible: true, secondsVisible: false },
      handleScale: { axisPressedMouseMove: true, mouseWheel: true, pinch: true },
      handleScroll: { mouseWheel: true, pressedMouseMove: true, horzTouchDrag: true, vertTouchDrag: true },
      width: Math.max(320, container.clientWidth || 800),
      height: 420,
    });

    this.candles = this.chart.addCandlestickSeries({
      upColor: "#22c55e",
      downColor: "#ef4444",
      borderUpColor: "#22c55e",
      borderDownColor: "#ef4444",
      wickUpColor: "#22c55e",
      wickDownColor: "#ef4444",
    });
    this.volume = this.chart.addHistogramSeries({
      priceFormat: { type: "volume" },
      priceScaleId: "",
      color: "#38bdf8",
    });
    this.chart.priceScale("").applyOptions({ scaleMargins: { top: 0.82, bottom: 0 } });
  }

  setData(candles: MarketCandle[]): void {
    const candleData: CandlestickData[] = candles.map((c) => ({
      time: c.time as UTCTimestamp,
      open: c.open,
      high: c.high,
      low: c.low,
      close: c.close,
    }));
    const volumeData: HistogramData[] = candles.map((c) => ({
      time: c.time as UTCTimestamp,
      value: c.volume,
      color: c.close >= c.open ? "rgba(34,197,94,0.4)" : "rgba(239,68,68,0.4)",
    }));
    this.candles.setData(candleData);
    this.volume.setData(volumeData);
    this.chart.timeScale().fitContent();
  }

  destroy(): void {
    this.chart.remove();
  }
}
