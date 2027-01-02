"use client";
import { useCallback, useEffect, useRef, useState } from "react";

export class ApiError extends Error {
  constructor(public status: number, public code: string, message: string) { super(message); }
}

export async function api<T = void>(path: string, method = "GET", body?: unknown): Promise<T> {
  let r: Response;
  try {
    r = await fetch(`/api${path}`, { method, headers: { "X-Ynot-Request": "1", ...(body ? { "Content-Type": "application/json" } : {}) }, body: body ? JSON.stringify(body) : undefined });
  } catch { throw new ApiError(0, "OFFLINE", "Cannot reach the server. Check your connection."); }
  if (r.status === 204) return undefined as T;
  const data = await r.json().catch(() => null);
  if (!r.ok) throw new ApiError(r.status, data?.code ?? "UNKNOWN", data?.message ?? "The server did not respond correctly.");
  return data as T;
}

/** Loads a path and optionally refreshes it. After a failed refresh the old data stays, with `error` set so the page can say so. */
export function useApi<T>(path: string | null, every = 0, whenHidden = false) {
  const [state, set] = useState<{ path: string | null; data?: T; error?: ApiError }>({ path });
  const latest = useRef(0);
  const reload = useCallback(async () => {
    if (!path) return;
    const call = ++latest.current;
    try {
      const data = await api<T>(path);
      if (call === latest.current) set({ path, data });
    } catch (e) {
      const error = e as ApiError;
      if (error.status === 401) { location.href = "/"; return; }
      if (call === latest.current) set((s) => ({ path, data: s.path === path ? s.data : undefined, error }));
    }
  }, [path]);
  useEffect(() => {
    void reload();
    if (!every) return;
    const t = setInterval(() => { if (whenHidden || !document.hidden) void reload(); }, every);
    return () => clearInterval(t);
  }, [reload, every, whenHidden]);
  const current = state.path === path;
  return { data: current ? state.data : undefined, error: current ? state.error : undefined, reload };
}

export type Me = { email: string; organization: string; role: string; permissions: string[] };
export type Status = { provider: string; state: string; lastSuccess: string | null; lastError: string | null };
export type Instrument = { symbol: string; baseCurrency: string; quantityIncrement: number; priceIncrement: number; minNotional: number; tradingEnabled: boolean };
export type Quote = { symbol: string; bid: number; ask: number; last: number; asOf: string; retrievedAt: string; source: string; status: string };
export type Candle = { openTime: string; open: number; high: number; low: number; close: number; volume: number };
export type CandleSet = { source: string; status: string; missing: number; candles: Candle[]; indicators: Record<"sma20" | "sma50" | "rsi14" | "atr14", (number | null)[]> };
export type Policy = { maxOrderNotional: number; maxPositionNotional: number; maxGrossExposure: number; maxDailyLoss: number; maxDrawdownPct: number; maxOpenPositions: number; maxOrdersPerMinute: number; maxQuoteAgeSeconds: number; killSwitch: boolean };
export type Position = { symbol: string; quantity: number; averageCost: number; bid: number | null; marketValue: number | null; unrealizedPnl: number | null; quoteAsOf: string | null };
export type Account = { id: string; name: string; startingCash: number; cash: number; equity: number | null; dayPnl: number | null; drawdownPct: number | null; exposure: number | null; valuationReliable: boolean; positions: Position[]; risk: { policy: Policy; version: number; updatedAt: string }; assumptions: { feeRate: number; slippageRate: number } };
export type Order = { id: string; symbol: string; side: string; type: string; quantity: number; limitPrice: number | null; stopPrice: number | null; status: string; reasons: { code: string; message: string }[]; fillPrice: number | null; fee: number | null; realizedPnl: number | null; createdAt: string };
export type Spec = { kind: string; fast: number; slow: number; rsiPeriod: number; rsiBuyBelow: number; rsiSellAbove: number; modelId?: string | null };
export type Strategy = { id: string; name: string; versions: { id: string; version: number; spec: Spec; createdAt: string }[] };
export type Bot = { id: string; name: string; accountId: string; strategyVersionId: string; strategyName: string; strategyVersion: number; spec: Spec; symbol: string; granularity: number; allocationPct: number; configVersion: number; status: string; note: string; lastBar: string | null; lastHeartbeat: string | null; startingCash: number; realizedPnl: number; fees: number; closedTrades: number; wins: number; responding: boolean };
export type Alerts = { unread: number; items: { id: number; severity: string; message: string; at: string; unread: boolean; source: string; botId: string | null }[] };
export type History = { granularity: number; points: Point[]; missing: number; maxDrawdownPct: number };
export type Model = {
  id: string; number: number; kind: string; symbol: string; granularity: number; horizon: number; bars: number; status: string; error: string | null; dataSource: string | null; dataSha256: string | null; missingBars: number | null; trainer: string | null; createdAt: string; retiredAt: string | null;
  report: null | {
    attempt: number; pValue: number; requiredPValue: number; logLoss: number; guessLogLoss: number; accuracyPct: number; guessAccuracyPct: number; equity: Point[]; holdEquity: Point[];
    folds?: { from: string; to: string; trainingRows: number; accuracyPct: number; guessAccuracyPct: number; returnPct: number }[];
    comparisons: { name: string; returnPct: number; maxDrawdownPct: number; trades: number; fees: number }[]; checks: { name: string; passed: boolean; detail: string }[];
  };
};
export type Progress = { status: "Passed" | "Open" | "Locked"; attempts: { attempt: number; score: number; total: number; passed: boolean; at: string }[]; revise: string[] };
export type AcademyOverview = { lessons: { slug: string; title: string; level: number; minutes: number; progress: Progress }[]; practical: Progress };
export type LessonPage = { slug: string; title: string; version: number; body: string; attempt: number; passMark: number; progress: Progress; questions: { text: string; options: string[] | null; unit: string | null }[] | null };
export type Marked = { score: number; total: number; passed: boolean; revise: string[]; results: { right: boolean; explanation: string; section: string }[] };
export type PracticalPage = { progress: Progress; accounts: { id: string; name: string }[]; riskPct: number; stopPct: number };
export type PracticalMarked = { passed: boolean; symbol: string; quantity: number; soldAt: string; checks: { name: string; passed: boolean; detail: string }[] };
export type Point = { time: string; equity: number };
export type Metrics = { totalReturnPct: number; netProfit: number; buyAndHoldReturnPct: number; maxDrawdownPct: number; sharpe: number | null; sortino: number | null; trades: number; winRatePct: number | null; profitFactor: number | null; expectancy: number | null; averageWin: number | null; averageLoss: number | null; exposurePct: number; totalFees: number };
export type Segment = { from: string; to: string; bars: number; metrics: Metrics; trades: { entryTime: string; entryPrice: number; exitTime: string; exitPrice: number; pnl: number; fees: number; closedAtEndOfTest: boolean }[]; equity: { time: string; equity: number }[] };
export type Backtest<R = { inSample: Segment; outOfSample: Segment }> = { id: string; symbol: string; granularity: number; request: { strategy: Spec; feePct: number; halfSpreadPct: number; slippagePct: number; startingCash: number }; result: R; dataSource: string; dataSha256: string; bars: number; missingBars: number; createdAt: string };

const nf = (d: number) => new Intl.NumberFormat("en-US", { minimumFractionDigits: d, maximumFractionDigits: d });
export const money = (v: number | null | undefined) => (v == null ? "Unknown" : nf(2).format(v));
export const signed = (v: number | null | undefined, d = 2, unit = "") => (v == null ? "–" : `${v > 0 ? "+" : v < 0 ? "−" : ""}${nf(d).format(Math.abs(v))}${unit}`);
export const num = (v: number | null | undefined, d = 2, unit = "") => (v == null ? "–" : nf(d).format(v) + unit);
export const qty = (v: number) => new Intl.NumberFormat("en-US", { maximumFractionDigits: 8 }).format(v);
export const when = (s: string) => new Date(s).toLocaleString(undefined, { dateStyle: "medium", timeStyle: "short" });
export const tone = (v: number | null | undefined) => (v == null || v === 0 ? "" : v > 0 ? "up" : "down");
export const modelKinds: Record<string, string> = { Logistic: "Logistic regression", BoostedTrees: "Boosted trees" };
export const timeframes: Record<number, string> = { 300: "5 min", 900: "15 min", 3600: "1 hour", 21600: "6 hours", 86400: "1 day" };
