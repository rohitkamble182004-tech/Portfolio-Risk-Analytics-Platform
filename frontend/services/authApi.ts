// frontend/services/authApi.ts
// Session authentication against ASP.NET Core (`/api/v1/auth`).

import { apiClient } from "./apiClient";
const TOKEN_STORAGE_KEY = "risklens_token";

export interface LoginResponse {
  userId: string;
  organizationId: string;
  email: string;
  roles: string[];
  permissions: string[];
  accessToken: string;
  accessTokenExpiresAtUtc: string;
  csrfToken: string;
  sessionId: string;
}

export interface RegistrationStatus {
  registrationOpen: boolean;
  inviteRequired: boolean;
}

export interface RegisterRequest {
  email: string;
  password: string;
  organizationName?: string;
  inviteToken?: string;
}

export const authApi = {
  login(email: string, password: string): Promise<LoginResponse> {
    return apiClient.post<LoginResponse>("/auth/login", { email, password });
  },

  register(request: RegisterRequest): Promise<LoginResponse> {
    return apiClient.post<LoginResponse>("/auth/register", request);
  },

  registrationStatus(): Promise<RegistrationStatus> {
    return apiClient.get<RegistrationStatus>("/auth/registration-status");
  },

  storeToken(token: string): void {
    localStorage.setItem(TOKEN_STORAGE_KEY, token);
  },

  getToken(): string | null {
    return localStorage.getItem(TOKEN_STORAGE_KEY);
  },

  clearToken(): void {
    localStorage.removeItem(TOKEN_STORAGE_KEY);
  },

  isAuthenticated(): boolean {
    return Boolean(this.getToken());
  },
};

export { TOKEN_STORAGE_KEY };
export default authApi;
