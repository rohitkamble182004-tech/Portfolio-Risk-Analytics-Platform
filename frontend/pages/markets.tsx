import React, { useMemo, useState } from "react";
import type { NextPage } from "next";
import Head from "next/head";
import { AppShell } from "../components/Layout/AppShell";
import CandleChart from "../components/charts/CandleChart";
import WatchlistPanel from "../components/charts/WatchlistPanel";
import { MarketInterval, SignalRMarketHub } from "../services/marketApi";

const MarketsPage: NextPage = () => {
  const [symbol, setSymbol] = useState("AAPL");
  const [interval, setInterval] = useState<MarketInterval>("1d");
  const hub = useMemo(() => new SignalRMarketHub(), []);

  return (
    <>
      <Head><title>Markets — RiskLens</title></Head>
      <AppShell active="markets" headerCenter="Live Market Terminal">
        <div className="market-terminal">
          <WatchlistPanel hub={hub} selectedSymbol={symbol} onSelectSymbol={setSymbol} />
          <CandleChart symbol={symbol} interval={interval} onIntervalChange={setInterval} hub={hub} />
        </div>
      </AppShell>
    </>
  );
};

export default MarketsPage;
