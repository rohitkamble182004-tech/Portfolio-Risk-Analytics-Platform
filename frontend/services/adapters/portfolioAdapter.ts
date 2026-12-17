// Phase4F contract adapters: normalize FastAPI (rollback) + ASP.NET Core
// (`PortfolioOut`, `HoldingOut`, `PortfolioSummary`, `PortfolioCreateResponse`)
// shapes into the existing frontend contract. No analytics changes.

import type { Portfolio, PortfolioSummary, Holding, AssetClass, Currency } from "../../types/portfolio";

const num = (value: unknown, fallback = 0): number => {
  const n = Number(value);
  return Number.isFinite(n) ? n : fallback;
};

const str = (value: unknown, fallback = ""): string => (typeof value === "string" ? value : fallback);

const ASSET_CLASSES: AssetClass[] = ["equity","bond","commodity","cash","crypto","alternative","real_estate"];

const assetClass = (value: unknown): AssetClass => {
  const v = str(value, "equity").toLowerCase();
  return ASSET_CLASSES.includes(v as AssetClass) ? (v as AssetClass) : "equity";
};

const currency = (value: unknown): Currency => {
  const v = str(value, "USD").toUpperCase();
  return (["USD","EUR","GBP","JPY","INR","CHF","CAD","AUD"].includes(v) ? v : "USD") as Currency;
};

export function adaptHolding(h: any): Holding {
  const quantity = num(h?.quantity ?? h?.Quantity);
  const avgCost = num(h?.avg_Cost ?? h?.avg_cost ?? h?.avgCost ?? h?.AvgCost);
  const currentPrice = num(h?.currentPrice ?? h?.current_price ?? h?.CurrentPrice ?? h?.current_price ?? avgCost, avgCost);
  const marketValue = num(h?.marketValue ?? h?.market_value ?? h?.MarketValue ?? h?.market_value ?? currentPrice * quantity);
  const gainLoss = num(h?.gainLoss ?? h?.gain_loss ?? h?.GainLoss ?? h?.gain_loss ?? marketValue - avgCost * quantity);
  const gainLossPct = num(h?.gainLossPct ?? h?.gain_loss_pct ?? h?.GainLossPct ?? h?.gain_loss_pct ?? (avgCost * quantity > 0 ? (gainLoss / (avgCost * quantity)) * 100 : 0));
  const ticker = str(h?.ticker ?? h?.Ticker);
  return {
    id: str(h?.id ?? h?.Id),
    ticker,
    name: str(h?.name ?? h?.Name, ticker),
    asset_Class: assetClass(h?.asset_Class ?? h?.assetClass ?? h?.asset_class ?? h?.AssetClass ?? h?.asset_class),
    quantity,
    avg_Cost: avgCost,
    currentPrice,
    marketValue,
    weight: num(h?.weight ?? h?.Weight),
    gainLoss,
    gainLossPct,
    ...(h?.sector ? { sector: str(h.sector) } : {}),
    ...(h?.country ? { country: str(h.country) } : {}),
    ...(h?.exchange ? { exchange: str(h.exchange) } : {}),
    ...(h?.isin ? { isin: str(h.isin) } : {}),
    ...(h?.currency ? { currency: currency(h.currency) } : {}),
    ...(h?.priceUpdatedAt ? { priceUpdatedAt: str(h.priceUpdatedAt) } : {}),
    ...(h?.notes ? { notes: str(h.notes) } : {}),
  };
}

export function adaptPortfolio(p: any): Portfolio {
  const holdingsRaw: any[] = Array.isArray(p?.holdings) ? p.holdings : Array.isArray(p?.Holdings) ? p.Holdings : [];
  const holdings = holdingsRaw.map(adaptHolding);
  const computedCost = holdings.reduce((sum, h) => sum + num(h.quantity) * num(h.avg_Cost), 0);
  const computedValue = holdings.reduce((sum, h) => sum + num(h.marketValue), 0);

  const isAspNet = p?.marketValue !== undefined || p?.pnl !== undefined || p?.returnPct !== undefined;
  const totalValue = num(p?.totalValue ?? p?.total_value ?? p?.marketValue ?? p?.market_value ?? p?.MarketValue ?? computedValue);
  const totalCostRaw = p?.totalCost ?? p?.total_cost ?? (isAspNet ? computedCost : p?.value ?? p?.Value) ?? computedCost;
  const totalCost = num(totalCostRaw, computedCost);
  const totalGainLoss = num(p?.totalGainLoss ?? p?.total_gain_loss ?? p?.pnl ?? p?.Pnl ?? totalValue - totalCost);
  const totalGainLossPct = num(
    p?.totalGainLossPct ?? p?.total_gain_loss_pct ?? p?.returnPct ?? p?.return_pct ?? p?.ReturnPct ?? (totalCost > 0 ? (totalGainLoss / totalCost) * 100 : 0),
  );

  return {
    id: str(p?.id ?? p?.Id),
    name: str(p?.name ?? p?.Name),
    ...(p?.description ? { description: str(p.description ?? p.Description) } : {}),
    currency: currency(p?.currency ?? p?.Currency ?? "USD"),
    ...((p?.benchmark ?? p?.Benchmark) ? { benchmark: str(p.benchmark ?? p.Benchmark) } : {}),
    holdings,
    totalValue,
    totalCost,
    totalGainLoss,
    totalGainLossPct,
    createdAt: str(p?.createdAt ?? p?.created_at ?? p?.CreatedAt ?? new Date(0).toISOString()),
    updatedAt: str(p?.updatedAt ?? p?.updated_at ?? p?.UpdatedAt ?? p?.createdAt ?? p?.CreatedAt ?? new Date(0).toISOString()),
    ...(p?.owner ? { owner: str(p.owner) } : {}),
    ...(Array.isArray(p?.tags) ? { tags: p.tags.map(String) } : {}),
  };
}

export function adaptPortfolioSummary(p: any): PortfolioSummary {
  const createdAt = str(p?.createdAt ?? p?.created_at ?? p?.CreatedAt ?? new Date(0).toISOString());
  return {
    id: str(p?.id ?? p?.Id),
    name: str(p?.name ?? p?.Name),
    ...(p?.description ? { description: str(p.description ?? p.Description) } : {}),
    currency: currency(p?.currency ?? p?.Currency ?? "USD"),
    holdingsCount: num(p?.holdingsCount ?? p?.holdingCount ?? p?.holdings_count ?? p?.HoldingCount ?? (Array.isArray(p?.holdings) ? p.holdings.length : 0)),
    totalValue: num(p?.totalValue ?? p?.value ?? p?.Value ?? p?.marketValue ?? p?.market_value ?? p?.MarketValue),
    totalCost: num(p?.totalCost ?? p?.total_cost ?? p?.value ?? p?.Value),
    totalGainLoss: num(p?.totalGainLoss ?? p?.total_gain_loss ?? p?.pnl ?? p?.Pnl),
    totalGainLossPct: num(p?.totalGainLossPct ?? p?.total_gain_loss_pct ?? p?.returnPct ?? p?.return_pct ?? p?.ReturnPct),
    updatedAt: str(p?.updatedAt ?? p?.updated_at ?? p?.UpdatedAt ?? createdAt),
    createdAt,
  };
}
