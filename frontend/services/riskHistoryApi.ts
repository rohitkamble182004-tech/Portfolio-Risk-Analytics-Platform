// Phase4F risk history API client (additive; backend `RiskManagementController`).

import { apiClient } from "./apiClient";

export interface RiskHistoryItem {
  riskHistoryId: string;
  organizationId: string;
  portfolioId?: string | null;
  initiatingUserId: string;
  requestId: string;
  sourceRiskCalculationId: string;
  sourceSimulationResultId?: string | null;
  calculationType: string;
  method: string;
  status: string;
  requestSnapshot: string;
  requestSnapshotHash: string;
  resultSnapshot: string;
  calculationVersion: string;
  engineVersion: string;
  simulationModel: string;
  marketDataSource: string;
  marketDataAsOfReference: string;
  marketDataIsSynthetic: boolean;
  randomSeed?: number | null;
  actualRandomSeed?: number | null;
  durationMs: number;
  warnings: string[];
  validationErrors: string[];
  correlationId: string;
  traceId: string;
  traceContext: string;
  traceParent?: string | null;
  traceState?: string | null;
  createdAtUtc: string;
  completedAtUtc: string;
}

export interface RiskHistoryPage {
  items: RiskHistoryItem[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
}

export interface RiskHistoryQuery {
  from?: string;
  to?: string;
  method?: string;
  status?: string;
  calculationType?: string;
  page?: number;
  pageSize?: number;
  sortBy?: string;
  sortDirection?: string;
}

export const riskHistoryApi = {
  list(portfolioId: string, query: RiskHistoryQuery = {}): Promise<RiskHistoryPage> {
    return apiClient.get<RiskHistoryPage>(`/portfolios/${portfolioId}/risk-history`, query as Record<string, unknown>);
  },

  get(portfolioId: string, riskHistoryId: string): Promise<RiskHistoryItem> {
    return apiClient.get<RiskHistoryItem>(`/portfolios/${portfolioId}/risk-history/${riskHistoryId}`);
  },
};
