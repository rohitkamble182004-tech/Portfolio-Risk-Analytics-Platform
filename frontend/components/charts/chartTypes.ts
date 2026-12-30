import { INTERVAL_MS, MarketCandle, MarketCandleEvent, MarketInterval } from "../../services/marketApi";

export type ConnectionBadgeState = "Live" | "Delayed" | "Reconnecting" | "Down" | "Connecting";

export function deriveBadgeState(
  hubState: "connecting" | "connected" | "reconnecting" | "disconnected",
  delayedFlag: boolean | undefined,
  streamDown = false
): ConnectionBadgeState {
  if (hubState === "reconnecting") return "Reconnecting";
  if (hubState === "connecting") return "Connecting";
  if (hubState === "disconnected" || streamDown) return "Down";
  // Delayed feeds are NEVER labeled Live.
  return delayedFlag === true ? "Delayed" : "Live";
}

export function eventToCandle(event: MarketCandleEvent): MarketCandle | null {
  const c = event?.candle;
  if (!c) return null;
  const time = typeof c.bucketStartMs === "number"
    ? Math.floor(c.bucketStartMs / 1000)
    : typeof c.t === "string" ? Math.floor(Date.parse(c.t) / 1000) : NaN;
  const open = Number(c.o ?? c.open);
  const high = Number(c.h ?? c.high);
  const low = Number(c.l ?? c.low);
  const close = Number(c.c ?? c.close);
  const volume = Number(c.v ?? c.volume ?? 0);
  if (!Number.isFinite(time) || !Number.isFinite(open) || !Number.isFinite(high)
    || !Number.isFinite(low) || !Number.isFinite(close)) return null;
  return {
    time,
    open,
    high,
    low,
    close,
    volume: Number.isFinite(volume) ? volume : 0,
    source: c.source,
    delayedFlag: Boolean(c.delayedFlag ?? c.delayed_flag ?? false),
    isClosed: c.isClosed === true,
  };
}

/** Directional in-place update; returns null for late ticks or gap jumps (no fabricated fills). */
export function applyCandleEvent(
  existing: MarketCandle[],
  candle: MarketCandle,
  interval: MarketInterval,
  isClose: boolean
): { candles: MarketCandle[]; gap: boolean } {
  if (existing.length === 0) return { candles: [candle], gap: false };
  const last = existing[existing.length - 1];
  const step = INTERVAL_MS[interval] / 1000;
  if (candle.time < last.time) return { candles: existing, gap: false }; // late tick dropped
  if (candle.time === last.time) {
    const next = [...existing];
    next[next.length - 1] = isClose ? { ...candle, isClosed: true } : { ...last, ...candle, isClosed: false };
    return { candles: next, gap: false };
  }
  if (candle.time > last.time + step) {
    // Gap detected: never fabricate intermediate bars; surface insufficient data.
    return { candles: existing, gap: true };
  }
  return { candles: [...existing, candle], gap: false };
}

/** Derive US Regular-session open/closed from the clock (America/New_York), never fabricated. */
export function deriveMarketSession(now: Date = new Date()): { status: "open" | "closed"; note: string } {
  let parts: Intl.DateTimeFormatPart[];
  try {
    parts = new Intl.DateTimeFormat("en-US", {
      timeZone: "America/New_York",
      weekday: "short",
      hour: "2-digit",
      minute: "2-digit",
      hour12: false,
    }).formatToParts(now);
  } catch {
    return { status: "closed", note: "Session clock unavailable" };
  }
  const get = (type: string) => parts.find((p) => p.type === type)?.value ?? "";
  const day = get("weekday");
  const hour = Number(get("hour") === "24" ? "0" : get("hour"));
  const minute = Number(get("minute"));
  const minutes = hour * 60 + minute;
  const isWeekday = day !== "Sat" && day !== "Sun";
  const regular = isWeekday && minutes >= 9 * 60 + 30 && minutes < 16 * 60;
  return {
    status: regular ? "open" : "closed",
    note: regular ? "US regular session (derived from ET clock)" : "US market closed (derived from ET clock)",
  };
}

export { INTERVAL_MS };
