// frontend/pages/settings.tsx — Fixed Mobile, Tablet & Desktop

import React from "react";
import type { NextPage } from "next";
import Head from "next/head";
import { useSettingsPage } from "../hooks/useSettingsPage";
import { AppShell } from "../components/Layout/AppShell";
import { SettingsLoading } from "../components/settings/SettingsLoading";
import { SimulationDefaultsSection } from "../components/settings/SimulationDefaultsSection";
import { RiskAnalysisSection } from "../components/settings/RiskAnalysisSection";
import { DisplaySection } from "../components/settings/DisplaySection";
import { SystemInfoSection } from "../components/settings/SystemInfoSection";
import { settingsPageStyles } from "../styles/pages/settingsPage.styles";
import { BottomTabBar } from "../constants/navigation";

const SettingsPage: NextPage = () => {
  const {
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
  } = useSettingsPage();

  if (loading) {
    return (
      <>
        <Head><title>Settings — RiskLens</title></Head>
        <AppShell active="settings" headerCenter="Settings">
          <div className="page-header">
            <div>
              <h1 className="page-header__title">Preferences</h1>
              <p className="page-header__sub">Loading settings...</p>
            </div>
          </div>
          <SettingsLoading />
        </AppShell>
        <BottomTabBar active="settings" />
        <style>{settingsPageStyles}</style>
      </>
    );
  }

  return (
    <>
    
      <Head><title>Settings — RiskLens</title></Head>
      <AppShell active="settings" headerCenter="Settings">
        <div className="page-header">
          <div>
            <h1 className="page-header__title">Preferences</h1>
            <p className="page-header__sub">
              Configure default settings for risk analysis and simulation
            </p>
          </div>
        </div>

        <div className="settings-container">
          <SimulationDefaultsSection
            defaultSims={defaultSims}
            onDefaultSimsChange={setDefaultSims}
            defaultHorizon={defaultHorizon}
            onDefaultHorizonChange={setDefaultHorizon}
            defaultConfidence={defaultConfidence}
            onDefaultConfidenceChange={setDefaultConfidence}
          />

          <RiskAnalysisSection
            defaultMethod={defaultMethod}
            onDefaultMethodChange={setDefaultMethod}
          />

          <DisplaySection />

          <SystemInfoSection defaults={defaults} formatNumber={formatNumber} />

          <div className="settings-actions">
            <button className="btn btn-primary">Save Settings</button>
            <button className="btn btn-secondary">Reset to Defaults</button>
          </div>
        </div>
      </AppShell>

      <BottomTabBar active="settings" />

      <style>{settingsPageStyles}</style>
    </>
  );
};

export default SettingsPage;