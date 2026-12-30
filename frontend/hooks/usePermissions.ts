// Phase4F permission checks from verified `GET /auth/me` (`MeResponse.permissions`) via apiClient.
// Backend remains the authoritative authorization boundary; this only hides UI.

import { useEffect, useState, useCallback } from "react";
import { apiClient } from "../services/apiClient";

export interface MeResponse {
  userId: string;
  organizationId: string;
  email: string;
  emailConfirmed: boolean;
  isActive: boolean;
  roles: string[];
  permissions: string[];
}

export function usePermissions() {
  const [permissions, setPermissions] = useState<string[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    let cancelled = false;
    apiClient
      .get<MeResponse>("/auth/me")
      .then((me) => { if (!cancelled) setPermissions(me?.permissions ?? []); })
      .catch((e: any) => { if (!cancelled) setError(e?.message ?? "Permission check failed"); })
      .finally(() => { if (!cancelled) setLoading(false); });
    return () => { cancelled = true; };
  }, []);

  const has = useCallback((permission: string) => permissions.includes(permission), [permissions]);

  return { permissions, loading, error, has };
}
