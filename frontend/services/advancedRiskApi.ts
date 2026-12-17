import { apiClient } from "./apiClient";
import type { AdvancedRiskRequest, AdvancedRiskResponse } from "../types/advancedRisk";

export const advancedRiskApi = {
  calculate(request: AdvancedRiskRequest): Promise<AdvancedRiskResponse> {
    return apiClient.post<AdvancedRiskResponse>("/risk/advanced", request);
  },
};
