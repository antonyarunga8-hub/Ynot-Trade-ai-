"use client";
import { useState, type FormEvent } from "react";
import { EquityChart } from "@/components/charts";
import { Failed, Field, Loading, Notice, PageHead, Table, useCan } from "@/components/ui";
import { api, money, num, signed, timeframes, tone, useApi, when, type Backtest, type Metrics } from "@/lib/api";

type Summary = Backtest<{ in: Metrics; out: Metrics }>;
const describe = (s: Backtest["request"]["strategy"]) => (s.kind === "SmaCross" ? `Averages ${s.fast}/${s.slow}` : `RSI ${s.rsiPeriod}, ${s.rsiBuyBelow}/${s.rsiSellAbove}`);

export default function Backtests() {
  const list = useApi<Summary[]>("/backtests");
  const can = useCan("research");
  const [picked, pick] = useState<string | null>(null);
  const id = picked ?? list.data?.[0]?.id ?? null;
  return (
    <>
      <PageHead title="Backtests" guide="backtests" help="Replay a rule over past prices to see how it would have done after costs. Judge it on the out-of-sample part, which covers the later bars." />
      <div className={can ? "two" : "stack"}>
        {can && <Form done={(v) => { pick(v); void list.reload(); }} />}
        <div className="stack">
          {id && <Result id={id} />}
          <section className="panel stack"><h2>Saved runs</h2>
            {list.error && <Failed error={list.error} retry={list.reload} />}
            {!list.data && !list.error && <Loading what="saved runs" />}
            {list.data?.length === 0 && <p className="muted">No runs yet.{can && " Set up a strategy and run it."}</p>}
            {!!list.data?.length && (
              <Table label="Saved runs"><thead><tr><th>Run</th><th>Market</th><th>Strategy</th><th className="n">In-sample</th><th className="n">Out-of-sample</th><th className="n">Buy and hold</th></tr></thead>
                <tbody>{list.data.map((b) => <tr key={b.id} aria-selected={b.id === id}><td><button className="link" onClick={() => pick(b.id)}>{when(b.createdAt)}</button></td><td>{b.symbol}, {timeframes[b.granularity]}</td><td>{describe(b.request.strategy)}</td>
                  <td className={`n ${tone(b.result.in.totalReturnPct)}`}>{signed(b.result.in.totalReturnPct, 1, "%")}</td><td className={`n ${tone(b.result.out.totalReturnPct)}`}>{signed(b.result.out.totalReturnPct, 1, "%")}</td><td className="n">{signed(b.result.out.buyAndHoldReturnPct, 1, "%")}</td></tr>)}</tbody></Table>)}
          </section>
        </div>
      </div>
    </>
  );
}

function Form({ done }: { done: (id: string) => void }) {
  const [kind, setKind] = useState("SmaCross");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  async function submit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    const f = Object.fromEntries(new FormData(e.currentTarget)) as Record<string, string>;
    const strategy = kind === "SmaCross" ? { kind, fast: f.fast, slow: f.slow } : { kind, rsiPeriod: f.rsiPeriod, rsiBuyBelow: f.rsiBuyBelow, rsiSellAbove: f.rsiSellAbove };
    setBusy(true); setError("");
    try { done((await api<{ id: string }>("/backtests", "POST", { symbol: f.symbol, granularity: f.granularity, bars: f.bars, feePct: f.feePct, halfSpreadPct: f.halfSpreadPct, slippagePct: f.slippagePct, strategy })).id); }
    catch (x) { setError((x as Error).message); }
    setBusy(false);
  }
  const n = (name: string, label: string, value: number, step = "1") => <Field label={label}><input name={name} type="number" step={step} required defaultValue={value} /></Field>;
  return (
    <form className="panel stack" onSubmit={submit}>
      <h2>Set up a run</h2>
      <Field label="Market"><select name="symbol"><option>BTC-USD</option><option>ETH-USD</option><option>SOL-USD</option></select></Field>
      <div className="pair">
        <Field label="Timeframe"><select name="granularity" defaultValue="3600">{Object.entries(timeframes).map(([g, l]) => <option key={g} value={g}>{l}</option>)}</select></Field>
        <Field label="History"><select name="bars" defaultValue="2000">{[500, 1000, 2000, 3000].map((b) => <option key={b} value={b}>{b} bars</option>)}</select></Field>
      </div>
      <Field label="Strategy" hint={kind === "SmaCross" ? "Holds while the fast average is above the slow one." : "Buys when RSI falls below one level and sells above another."}>
        <select value={kind} onChange={(e) => setKind(e.target.value)}><option value="SmaCross">Moving average cross</option><option value="RsiReversion">RSI reversion</option></select>
      </Field>
      {kind === "SmaCross" ? <div className="pair">{n("fast", "Fast average", 20)}{n("slow", "Slow average", 50)}</div>
        : <>{n("rsiPeriod", "RSI length", 14)}<div className="pair">{n("rsiBuyBelow", "Buy below", 30)}{n("rsiSellAbove", "Sell above", 55)}</div></>}
      <h3>Costs per trade side</h3>
      {n("feePct", "Fee %", 0.6, "0.001")}
      <div className="pair">{n("halfSpreadPct", "Half spread %", 0.01, "0.001")}{n("slippagePct", "Slippage %", 0.02, "0.001")}</div>
      <button className="primary" disabled={busy}>{busy ? "Fetching prices and running…" : "Run backtest"}</button>
      {error && <Notice>{error}</Notice>}
    </form>
  );
}

const rows: [string, (m: Metrics) => string, ((m: Metrics) => string)?][] = [
  ["Return", (m) => signed(m.totalReturnPct, 2, "%"), (m) => tone(m.totalReturnPct)], ["Buy and hold, no costs", (m) => signed(m.buyAndHoldReturnPct, 2, "%"), (m) => tone(m.buyAndHoldReturnPct)],
  ["Net profit", (m) => signed(m.netProfit), (m) => tone(m.netProfit)], ["Fees paid", (m) => money(m.totalFees)], ["Largest drop from peak", (m) => num(m.maxDrawdownPct, 2, "%")],
  ["Trades", (m) => num(m.trades, 0)], ["Winning trades", (m) => num(m.winRatePct, 1, "%")], ["Profit factor", (m) => num(m.profitFactor)], ["Average result per trade", (m) => signed(m.expectancy)],
  ["Average win", (m) => signed(m.averageWin)], ["Average loss", (m) => signed(m.averageLoss)], ["Sharpe ratio, yearly", (m) => num(m.sharpe)], ["Sortino ratio, yearly", (m) => num(m.sortino)], ["Time in market", (m) => num(m.exposurePct, 1, "%")],
];

function Result({ id }: { id: string }) {
  const { data: b, error, reload } = useApi<Backtest>(`/backtests/${id}`);
  if (!b) return <section className="panel">{error ? <Failed error={error} retry={reload} /> : <Loading what="result" />}</section>;
  const { inSample, outOfSample } = b.result;
  return (
    <section className="panel stack" aria-label="Backtest result">
      <div><h2>{b.symbol}, {timeframes[b.granularity]}: {describe(b.request.strategy)}</h2><p className="small">Simulated on historical prices. A past result does not predict a future one. Chart times are in UTC, table times are local.</p></div>
      {outOfSample.metrics.trades < 30 && <Notice kind="warn">Only {outOfSample.metrics.trades} out-of-sample trades. That is too few to draw a conclusion.</Notice>}
      <EquityChart inSample={inSample} outOfSample={outOfSample} />
      <Table label="Backtest measures"><thead><tr><th>Measure</th><th className="n"><span className="swatch" style={{ background: "var(--muted)" }} />In-sample</th><th className="n"><span className="swatch" style={{ background: "var(--sim)" }} />Out-of-sample</th></tr></thead>
        <tbody>
          <tr><td>Period</td><td className="n">{when(inSample.from)} to {when(inSample.to)}</td><td className="n">{when(outOfSample.from)} to {when(outOfSample.to)}</td></tr>
          {rows.map(([label, show, color]) => <tr key={label}><td>{label}</td>{[inSample.metrics, outOfSample.metrics].map((m, i) => <td key={i} className={`n ${color?.(m) ?? ""}`}>{show(m)}</td>)}</tr>)}
        </tbody></Table>
      <p className="small">{b.bars} bars from {b.dataSource}{b.missingBars > 0 ? `, ${b.missingBars} missing at the provider` : ", none missing"}. Costs per side: {b.request.feePct}% fee, {b.request.halfSpreadPct}% half spread, {b.request.slippagePct}% slippage. Data fingerprint <code>{b.dataSha256.slice(0, 16)}</code></p>
    </section>
  );
}
