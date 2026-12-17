export interface AdvancedMetric {
  name: string;
  value: number | null;
  method: string;
  unit: string;
  inputsHash: string;
  dataWindowStart: string;
  dataWindowEnd: string;
  frequency: string;
  confidence: number | null;
  currency: string;
  annualization: string;
  dataSource: string;
  status: "ok" | "unavailable" | string;
  reason: string;
  assetClass: string;
  symbol: string;
}

export interface AdvancedRiskResponse {
  metrics: AdvancedMetric[];
  methodology: string;
  dataWindowStart: string;
  dataWindowEnd: string;
  source: string;
  warnings: string[];
  errors: string[];
  correlationId: string;
  requestId: string;
}

export interface AdvancedInstrumentInput {
  symbol: string;
  currency: string;
  assetClass?: string;
  frequency?: string;
  adjustmentType?: string;
  prices: number[];
  timestamps: string[];
  fxToBase?: number[];
}

export interface AdvancedRiskRequest {
  portfolioId?: string;
  window?: string;
  frequency?: string;
  confidence?: number;
  benchmark?: string;
  baseCurrency?: string;
  riskFreeRate?: number;
  horizonDays?: number;
  missingDataPolicy?: string;
  monteCarloSeed?: number | null;
  monteCarloPaths?: number;
  dataSource?: string;
  instruments: AdvancedInstrumentInput[];
}
