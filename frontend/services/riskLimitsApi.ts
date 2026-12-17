// Phase4F risk limits + breaches API client (additive; backend `RiskManagementController`).

import { apiClient } from "./apiClient";

export type RiskLimitScope = "portfolio" | "organization";
export type RiskLimitType =
  | "var" | "cvar" | "volatility" | "concentration" | "drawdown" | "exposure" | "custom";
export type RiskComparisonOperator =
  | "GreaterThan" | "GreaterThanOrEqual" | "LessThan" | "LessThanOrEqual" | "Equal" | "NotEqual";
export type RiskSeverity = "info" | "warning" | "critical";

export const RISK_LIMIT_READ_PERMISSION = "risklimits.read";
export const RISK_LIMIT_MANAGE_PERMISSION = "risklimits.manage";

export interface RiskLimit {
  riskLimitId: string;
  organizationId: string;
  portfolioId?: string | null;
  scope: RiskLimitScope;
  name: string;
  limitType: RiskLimitType;
  metric: string;
  threshold: number;
  comparisonOperator: RiskComparisonOperator;
  severity: RiskSeverity;
  enabled: boolean;
  effectiveFromUtc: string;
  effectiveToUtc?: string | null;
  description: string;
  createdByUserId: string;
  createdAtUtc: string;
  updatedAtUtc: string;
}

export interface RiskLimitPage {
  items: RiskLimit[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
}

export interface RiskLimitBreach {
  breachId: string;
  organizationId: string;
  portfolioId: string;
  riskLimitId: string;
  riskHistoryId: string;
  sourceRiskCalculationId: string;
  requestId: string;
  initiatingUserId: string;
  limitName: string;
  limitType: string;
  metric: string;
  actualValue: number;
  threshold: number;
  comparisonOperator: string;
  severity: string;
  scope: string;
  calculationType: string;
  method: string;
  safeMessage: string;
  failureCode: string;
  correlationId: string;
  traceId: string;
  traceContext: string;
  traceParent?: string | null;
  traceState?: string | null;
  idempotencyKey: string;
  occurredAtUtc: string;
  createdAtUtc: string;
}

export interface RiskLimitBreachPage {
  items: RiskLimitBreach[];
  totalCount: number;
  page: number;
  pageSize: number;
  totalPages: number;
}

export interface CreateRiskLimitRequest {
  name: string;
  scope?: RiskLimitScope;
  limitType?: RiskLimitType;
  metric?: string;
  threshold?: number;
  comparisonOperator?: RiskComparisonOperator;
  severity?: RiskSeverity;
  enabled?: boolean;
  effectiveFromUtc?: string | null;
  effectiveToUtc?: string | null;
  description?: string | null;
}

export interface UpdateRiskLimitRequest extends Required<Pick<CreateRiskLimitRequest, "name">> {
  scope?: RiskLimitScope;
  limitType?: RiskLimitType;
  metric?: string;
  threshold?: number;
  comparisonOperator?: RiskComparisonOperator;
  severity?: RiskSeverity;
  enabled?: boolean;
  effectiveFromUtc?: string | null;
  effectiveToUtc?: string | null;
  description?: string | null;
}

export interface RiskLimitFilters {
  enabled?: boolean;
  scope?: RiskLimitScope;
  limitType?: RiskLimitType;
  metric?: string;
  severity?: RiskSeverity;
  page?: number;
  pageSize?: number;
}

export interface RiskLimitBreachFilters {
  riskLimitId?: string;
  severity?: string;
  limitType?: string;
  from?: string;
  to?: string;
  page?: number;
  pageSize?: number;
}

const base = (portfolioId: string) => `/portfolios/${portfolioId}`;

export const riskLimitsApi = {
  list(portfolioId: string, filters: RiskLimitFilters = {}): Promise<RiskLimitPage> {
    return apiClient.get<RiskLimitPage>(`${base(portfolioId)}/risk-limits`, filters as Record<string, unknown>);
  },

  get(portfolioId: string, riskLimitId: string): Promise<RiskLimit> {
    return apiClient.get<RiskLimit>(`${base(portfolioId)}/risk-limits/${riskLimitId}`);
  },

  create(portfolioId: string, request: CreateRiskLimitRequest): Promise<RiskLimit> {
    return apiClient.post<RiskLimit>(`${base(portfolioId)}/risk-limits`, request);
  },

  update(portfolioId: string, riskLimitId: string, request: UpdateRiskLimitRequest): Promise<RiskLimit> {
    return apiClient.put<RiskLimit>(`${base(portfolioId)}/risk-limits/${riskLimitId}`, request);
  },

  remove(portfolioId: string, riskLimitId: string): Promise<void> {
    return apiClient.delete<void>(`${base(portfolioId)}/risk-limits/${riskLimitId}`);
  },

  breaches(portfolioId: string, filters: RiskLimitBreachFilters = {}): Promise<RiskLimitBreachPage> {
    return apiClient.get<RiskLimitBreachPage>(`${base(portfolioId)}/risk-limit-breaches`, filters as Record<string, unknown>);
  },
};
