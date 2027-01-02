"use client";
import Link from "next/link";
import { useState, type FormEvent } from "react";
import { ModelChart } from "@/components/charts";
import { Failed, Field, Loading, Notice, PageHead, Table, useCan } from "@/components/ui";
import { api, modelKinds, num, signed, timeframes, tone, useApi, when, type Model } from "@/lib/api";

const title = (m: Model) => `Model ${m.number}: ${m.symbol}, ${timeframes[m.granularity]}`;
const state = (m: Model) => (m.retiredAt ? "Retired" : { Training: "Training", Passed: "Approved", Rejected: "Not approved", Error: "Failed" }[m.status]!);
const ahead = (bars: number) => (bars === 1 ? "next bar" : `next ${bars} bars`);

export default function Models() {
  const list = useApi<Model[]>("/models", 4_000);
  const can = useCan("research");
  const [picked, pick] = useState<string | null>(null);
  const id = picked ?? list.data?.[0]?.id;
  const current = list.data?.find((m) => m.id === id);
  return (
    <>
      <PageHead title="AI models" guide="ai-models" help="Train a model to estimate whether the price will rise, then test it on prices it has never seen. Only a model that passes every check can drive a bot. Most will not pass, because short-term prices are very hard to predict." />
      <div className={can ? "two" : "stack"}>
        {can && <Form training={!!list.data?.some((m) => m.status === "Training")} done={(v) => { pick(v); void list.reload(); }} />}
        <div className="stack">
          {current && <Detail key={`${current.id}${current.status}${current.retiredAt}`} id={current.id} changed={list.reload} />}
          <section className="panel stack"><h2>Training history</h2>
            {list.error && <Failed error={list.error} retry={list.reload} />}
            {!list.data && !list.error && <Loading what="models" />}
            {list.data?.length === 0 && <p className="muted">No models yet.{can && " Choose a market and train one."}</p>}
            {!!list.data?.length && (
              <Table label="Training history"><thead><tr><th>Model</th><th>Type</th><th>Forecasts</th><th>Result</th><th className="n">Return</th><th className="n">Buy and hold</th></tr></thead>
                <tbody>{list.data.map((m) => { const c = m.report?.comparisons; return (
                  <tr key={m.id} aria-selected={m.id === id}><td><button className="link" onClick={() => pick(m.id)}>{title(m)}</button></td><td>{modelKinds[m.kind]}</td><td>{ahead(m.horizon)}</td><td>{state(m)}</td>
                    <td className={`n ${tone(c?.[0].returnPct)}`}>{signed(c?.[0].returnPct, 1, "%")}</td><td className="n">{signed(c?.[1].returnPct, 1, "%")}</td></tr>); })}</tbody></Table>)}
          </section>
        </div>
      </div>
    </>
  );
}

function Form({ training, done }: { training: boolean; done: (id: string) => void }) {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  async function submit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    const body = Object.fromEntries(new FormData(e.currentTarget));
    setBusy(true); setError("");
    try { done((await api<{ id: string }>("/models", "POST", body)).id); } catch (x) { setError((x as Error).message); }
    setBusy(false);
  }
  return (
    <form className="panel stack" onSubmit={submit}>
      <h2>Train a model</h2>
      <Field label="Market"><select name="symbol"><option>BTC-USD</option><option>ETH-USD</option><option>SOL-USD</option></select></Field>
      <Field label="Model type" hint="Logistic regression is the simpler one. Boosted trees can find more complex patterns, and false ones."><select name="kind">{Object.entries(modelKinds).map(([k, l]) => <option key={k} value={k}>{l}</option>)}</select></Field>
      <div className="pair">
        <Field label="Timeframe"><select name="granularity" defaultValue="3600">{Object.entries(timeframes).map(([g, l]) => <option key={g} value={g}>{l}</option>)}</select></Field>
        <Field label="Forecast"><select name="horizon" defaultValue="24">{[1, 6, 24].map((h) => <option key={h} value={h}>{ahead(h)}</option>)}</select></Field>
      </div>
      <Field label="History" hint="The second half is used only for testing."><select name="bars" defaultValue="6000">{[1500, 3000, 6000, 10000].map((b) => <option key={b} value={b}>{num(b, 0)} bars</option>)}</select></Field>
      <button className="primary" disabled={busy || training}>{training ? "Training…" : "Train and test"}</button>
      <p className="small">Each scored attempt makes the next one harder to pass. This stops a lucky result from being approved.</p>
      {error && <Notice>{error}</Notice>}
    </form>
  );
}

function Detail({ id, changed }: { id: string; changed: () => void }) {
  const { data: m, error, reload } = useApi<Model>(`/models/${id}`);
  const can = useCan("research");
  const [message, setMessage] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  if (!m) return <section className="panel">{error ? <Failed error={error} retry={reload} /> : <Loading what="model" />}</section>;
  const r = m.report;
  const save = async (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const name = String(new FormData(e.currentTarget).get("name"));
    try { await api(`/models/${id}/strategy`, "POST", { name }); setMessage({ kind: "ok", text: `Saved as the strategy ${name}. You can now choose it for a bot.` }); } catch (x) { setMessage({ kind: "error", text: (x as Error).message }); }
  };
  const retire = async () => { try { await api(`/models/${id}/retire`, "POST"); changed(); } catch (x) { setMessage({ kind: "error", text: (x as Error).message }); } };
  const failed = r?.checks.filter((c) => !c.passed).length;
  return (
    <section className="panel stack" aria-label="Model result">
      <div><h2>{title(m)}</h2><p className="small">{modelKinds[m.kind]}, forecasting the {ahead(m.horizon)}. Trading results are simulated on historical prices.</p></div>
      {m.status === "Training" && <Notice kind="warn">Fetching prices, training and testing. This can take a few minutes, and you can leave this page.</Notice>}
      {m.status === "Error" && <Notice>{m.error}</Notice>}
      {m.status === "Rejected" && <Notice kind="warn">Not approved: it failed {failed} of {r!.checks.length} checks, so it cannot drive a bot.</Notice>}
      {m.status === "Passed" && !m.retiredAt && <Notice kind="ok">Approved for paper trading. It passed every check on past prices, which does not promise future results.</Notice>}
      {m.retiredAt && <Notice kind="warn">Retired on {when(m.retiredAt)}. Bots can no longer use it.</Notice>}
      {can && m.status === "Passed" && !m.retiredAt && (
        <form className="stack" onSubmit={save}>
          <Field label="Strategy name" hint="Saves the model as a strategy that bots can follow."><input name="name" required maxLength={60} defaultValue={`AI model ${m.number} ${m.symbol} ${timeframes[m.granularity]}`} /></Field>
          <div className="row"><button className="primary">Save as strategy</button><button type="button" className="danger" onClick={retire}>Retire model</button></div>
        </form>)}
      {message && <Notice kind={message.kind}>{message.text}</Notice>}
      {r && (
        <>
          <h3>Checks</h3>
          <Table label="Checks"><thead><tr><th>Check</th><th>Result</th><th>Detail</th></tr></thead><tbody>{r.checks.map((c) => <tr key={c.name}><td>{c.name}</td><td className={c.passed ? "up" : "down"}>{c.passed ? "Passed" : "Failed"}</td><td>{c.detail}</td></tr>)}</tbody></Table>
          <h3>Trading the forecasts</h3>
          <ModelChart model={r.equity} hold={r.holdEquity} />
          <Table label="Comparison"><thead><tr><th>Rule</th><th className="n">Return</th><th className="n">Largest drop</th><th className="n">Trades</th><th className="n">Fees</th></tr></thead>
            <tbody>{r.comparisons.map((c, i) => <tr key={c.name}><td>{i < 2 && <span className="swatch" style={{ background: i ? "var(--muted)" : "var(--sim)" }} />}{c.name}</td><td className={`n ${tone(c.returnPct)}`}>{signed(c.returnPct, 2, "%")}</td><td className="n">{num(c.maxDrawdownPct, 1, "%")}</td><td className="n">{c.trades}</td><td className="n">{num(c.fees)}</td></tr>)}</tbody></Table>
          <h3>Forecast quality</h3>
          <p>It called the direction correctly {num(r.accuracyPct, 1, "%")} of the time. Always guessing the more common direction scored {num(r.guessAccuracyPct, 1, "%")}. Forecast error was {num(r.logLoss, 4)} against {num(r.guessLogLoss, 4)} for guessing, where lower is better.</p>
          <Table label="Test periods"><thead><tr><th>Test period</th><th className="n">Trained on</th><th className="n">Correct</th><th className="n">Guessing</th><th className="n">Return</th></tr></thead>
            <tbody>{r.folds!.map((f) => <tr key={f.from}><td>{when(f.from)} to {when(f.to)}</td><td className="n">{num(f.trainingRows, 0)} bars</td><td className="n">{num(f.accuracyPct, 1, "%")}</td><td className="n">{num(f.guessAccuracyPct, 1, "%")}</td><td className={`n ${tone(f.returnPct)}`}>{signed(f.returnPct, 1, "%")}</td></tr>)}</tbody></Table>
          <p className="small">{num(m.bars, 0)} bars from {m.dataSource}{m.missingBars ? `, ${m.missingBars} missing at the provider` : ", none missing"}. All rules pay a 0.6% fee, 0.01% half spread and 0.02% slippage per side. Trained with {m.trainer}. Data fingerprint <code>{m.dataSha256!.slice(0, 16)}</code>. Attempt {r.attempt}. {m.status === "Passed" && <>A bot uses a final version trained the same way on the whole history. Choose it under <Link href="/bots">Bots</Link>.</>}</p>
        </>)}
    </section>
  );
}
