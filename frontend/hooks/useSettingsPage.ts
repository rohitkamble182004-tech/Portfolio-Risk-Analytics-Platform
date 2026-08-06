import { useState, useEffect } from "react";
import { simulationApi } from "../services/simulationApi";

export function useSettingsPage() {
  const [defaults, setDefaults] = useState<{
    num_simulations: number;
    max_simulations: number;
    time_horizon: number;
    confidence_level: number;
  } | null>(null);

  const [loading, setLoading] = useState(true);

  const [defaultSims, setDefaultSims] = useState(5000);
  const [defaultHorizon, setDefaultHorizon] = useState(252);
  const [defaultConfidence, setDefaultConfidence] = useState(0.95);
  const [defaultMethod, setDefaultMethod] = useState("historical");

  useEffect(() => {
    simulationApi.getDefaults()
      .then((d) => {
        setDefaults(d);
        setDefaultSims(d.num_simulations || 5000);
        setDefaultHorizon(d.time_horizon || 252);
        setDefaultConfidence(d.confidence_level || 0.95);
        setLoading(false);
      })
      .catch(() => {
        setDefaults({
          num_simulations: 5000,
          max_simulations: 100000,
          time_horizon: 252,
          confidence_level: 0.95,
        });
        setLoading(false);
      });
  }, []);

  const formatNumber = (value: number | undefined | null): string => {
    if (value == null || !Number.isFinite(value)) return "—";
    return value.toLocaleString();
  };

  return {
    defaults,
    loading,
    defaultSims,
    setDefaultSims,
    defaultHorizon,
    setDefaultHorizon,
    defaultConfidence,
    setDefaultConfidence,
    defaultMethod,
    setDefaultMethod,
    formatNumber,
  };
}