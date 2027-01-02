"use client";
import Link from "next/link";
import { useEffect, useState, type FormEvent } from "react";
import { AccountChart } from "@/components/charts";
import { describe } from "@/components/strategy";
import { Failed, Field, Loading, Notice, PageHead, Table, useCan } from "@/components/ui";
import { api, money, num, signed, timeframes, tone, useApi, when, type Account, type Bot, type History, type Strategy } from "@/lib/api";

type Form = { mode: "new" | "edit"; bot?: Bot };

export default function Bots() {
  const bots = useApi<Bot[]>("/bots", 5_000);
  const can = useCan("trade");
  const [picked, pick] = useState<string | null>(null);
  const [form, setForm] = useState<Form | null>(null);
  useEffect(() => { pick(new URLSearchParams(location.search).get("bot")); }, []); // a link from an alert names its bot
  const bot = bots.data?.find((b) => b.id === picked) ?? bots.data?.[0];
  const empty = bots.data?.length === 0;
  const open = form ?? (empty && can ? { mode: "new" as const } : null);
  return (
    <>
      <PageHead title="Bots" guide="bots" help="A bot follows one saved strategy on its own paper account. It decides once per closed price bar, and the risk engine checks every order it places. Bots run on the server, so you can close the browser.">
        {can && !open && <button className="primary" onClick={() => setForm({ mode: "new" })}>New bot</button>}
      </PageHead>
      {bots.error && <Failed error={bots.error} retry={bots.reload} />}
      {!bots.data && !bots.error && <Loading what="bots" />}
      {open && <BotForm key={`${open.mode}${open.bot?.id}`} form={open} close={empty ? undefined : () => setForm(null)} done={(id) => { setForm(null); if (id) pick(id); void bots.reload(); }} />}
      {empty && !can && <p className="panel muted">No bots yet. A trader or administrator can create one.</p>}
      {bot && (
        <>
          <section className="panel"><Table label="Bots"><thead><tr><th>Bot</th><th>Status</th><th>Market</th><th>Strategy</th><th className="n">Closed trades</th><th className="n">Realized</th></tr></thead>
            <tbody>{bots.data!.map((b) => (
              <tr key={b.id} aria-selected={b.id === bot.id}><td><button className="link" onClick={() => pick(b.id)}>{b.name}</button></td><td>{b.responding ? b.status : <span className="down">Not responding</span>}</td>
                <td>{b.symbol}, {timeframes[b.granularity]}</td><td>{b.strategyName} version {b.strategyVersion}</td><td className="n">{b.closedTrades}</td><td className={`n ${tone(b.realizedPnl)}`}>{signed(b.realizedPnl)}</td></tr>))}</tbody></Table></section>
          <Detail key={bot.id} bot={bot} changed={bots.reload} copy={() => setForm({ mode: "new", bot })} edit={() => setForm({ mode: "edit", bot })} />
        </>
      )}
    </>
  );
}

function Detail({ bot: b, changed, copy, edit }: { bot: Bot; changed: () => void; copy: () => void; edit: () => void }) {
  const account = useApi<Account>(`/paper/accounts/${b.accountId}`, 5_000);
  const events = useApi<{ id: number; kind: string; message: string; bar: string | null; at: string }[]>(`/bots/${b.id}/events`, 5_000);
  const can = useCan("trade");
  const [error, setError] = useState("");
  const a = account.data;
  const act = async (action: string) => { setError(""); try { await api(`/bots/${b.id}/${action}`, "POST"); } catch (x) { setError((x as Error).message); } changed(); void events.reload(); };
  const total = a?.equity == null ? null : a.equity - b.startingCash;
  return (
    <section className="panel stack" aria-label={`Bot ${b.name}`}>
      <div className="row spread">
        <div><h2>{b.name} is {b.status.toLowerCase()}</h2><p className="muted">{b.note || (b.status === "Stopped" ? "Start the bot to let it trade with simulated money." : "")}</p></div>
        {can && <div className="row">
          {b.status === "Running" ? <button onClick={() => act("pause")}>Pause</button> : <button className="primary" onClick={() => act("start")}>{b.status === "Paused" ? "Resume" : "Start"}</button>}
          {b.status !== "Stopped" && <button className="danger" onClick={() => act("stop")}>Stop</button>}
          {b.status === "Stopped" && <button onClick={edit}>Change settings</button>}
          <button onClick={copy}>Copy</button>
        </div>}
      </div>
      {!b.responding && <Notice>This bot has not reported for over 90 seconds. Check that the server is running.</Notice>}
      {error && <Notice>{error}</Notice>}
      <dl className="facts">
        <div><dt>Account value</dt><dd>{a ? money(a.equity) : "–"}</dd></div><div><dt>Result since creation</dt><dd className={tone(total)}>{signed(total)}</dd></div>
        <div><dt>Holding</dt><dd>{a ? a.positions.map((p) => `${num(p.quantity, 4)} ${p.symbol.split("-")[0]}`).join(", ") || "Cash only" : "–"}</dd></div>
        <div><dt>Winning trades</dt><dd>{b.closedTrades ? `${b.wins} of ${b.closedTrades}` : "–"}</dd></div><div><dt>Fees paid</dt><dd>{money(b.fees)}</dd></div>
      </dl>
      {account.error && <Failed error={account.error} retry={account.reload} />}
      <p className="small">{describe(b.spec)} on {b.symbol}, {timeframes[b.granularity]} bars, using up to {num(b.allocationPct, 0)}% of cash. Settings version {b.configVersion}. {b.lastBar && `Last bar checked opened ${when(b.lastBar)}. `}Started with {money(b.startingCash)} simulated USD. See its orders in <Link href="/trade" onClick={() => { localStorage.account = b.accountId; }}>Paper trading</Link> and its limits in <Link href="/risk" onClick={() => { localStorage.account = b.accountId; }}>Risk limits</Link>.</p>
      <Past bot={b} />
      <h3>Activity</h3>
      {events.error && <Failed error={events.error} retry={events.reload} />}
      {events.data && <Table label="Bot activity"><thead><tr><th>Time</th><th>Type</th><th>What happened</th></tr></thead><tbody>{events.data.map((e) => <tr key={e.id}><td style={{ whiteSpace: "nowrap" }}>{when(e.at)}</td><td>{e.kind}</td><td>{e.message}</td></tr>)}</tbody></Table>}
    </section>
  );
}

function Past({ bot }: { bot: Bot }) {
  const { data, error, reload } = useApi<History>(`/paper/accounts/${bot.accountId}/history`, 60_000);
  const last = data?.points.at(-1);
  return (
    <>
      <h3>Account history</h3>
      {error && <Failed error={error} retry={reload} />}{!data && !error && <Loading what="account history" />}
      {data && data.points.length < 4 && <p className="muted">The chart appears about 15 minutes after the bot is created.</p>}
      {data && last && data.points.length >= 4 && <>
        <AccountChart points={data.points} start={bot.startingCash} />
        <p className="small">Simulated. From {when(data.points[0].time)} to {when(last.time)}, the value went from {money(bot.startingCash)} to {money(last.equity)}. The largest drop from a peak was {num(data.maxDrawdownPct, 1)}%. Calculated from the bot&apos;s trades and real closing prices of {timeframes[data.granularity]} bars.{data.missing > 0 && ` ${data.missing} points are left out because the provider has no price for them.`} Chart times are in UTC.</p>
      </>}
    </>
  );
}

function BotForm({ form: { mode, bot }, close, done }: { form: Form; close?: () => void; done: (id?: string) => void }) {
  const strategies = useApi<Strategy[]>("/strategies");
  const [error, setError] = useState("");
  async function submit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    const body = { startingCash: 0, ...Object.fromEntries(new FormData(e.currentTarget)) };
    try { if (mode === "edit") { await api(`/bots/${bot!.id}`, "PUT", body); done(); } else done((await api<{ id: string }>("/bots", "POST", body)).id); } catch (x) { setError((x as Error).message); }
  }
  if (!strategies.data) return <div className="panel">{strategies.error ? <Failed error={strategies.error} retry={strategies.reload} /> : <Loading what="strategies" />}</div>;
  if (!strategies.data.length) return <p className="panel">A bot needs saved rules to follow. <Link href="/strategies">Save a strategy first</Link>.</p>;
  return (
    <form className="panel stack" style={{ maxWidth: 720 }} onSubmit={submit}>
      <h2>{mode === "edit" ? `Change ${bot!.name}` : "New bot"}</h2>
      <div className="pair">
        <Field label="Bot name"><input name="name" required maxLength={50} defaultValue={bot ? (mode === "edit" ? bot.name : `${bot.name.slice(0, 44)} copy`) : ""} /></Field>
        <Field label="Strategy"><select name="strategyVersionId" defaultValue={bot?.strategyVersionId}>{strategies.data.flatMap((s) => s.versions.map((v) => <option key={v.id} value={v.id}>{s.name} version {v.version}: {describe(v.spec)}</option>))}</select></Field>
        <Field label="Market"><select name="symbol" defaultValue={bot?.symbol}><option>BTC-USD</option><option>ETH-USD</option><option>SOL-USD</option></select></Field>
        <Field label="Timeframe" hint="The bot decides once per bar."><select name="granularity" defaultValue={bot?.granularity ?? 3600}>{Object.entries(timeframes).map(([g, l]) => <option key={g} value={g}>{l}</option>)}</select></Field>
        {mode === "new" && <Field label="Starting cash (simulated USD)" hint="Kept in a paper account of its own."><input name="startingCash" type="number" min={100} max={1000000} step="0.01" required defaultValue={bot?.startingCash ?? 10000} /></Field>}
        <Field label="Cash to use per buy (%)" hint="Orders also stay within the account's risk limits."><input name="allocationPct" type="number" min={1} max={100} step="1" required defaultValue={bot?.allocationPct ?? 95} /></Field>
      </div>
      {error && <Notice>{error}</Notice>}
      <div className="row"><button className="primary">{mode === "edit" ? "Save settings" : "Create bot"}</button>{close && <button type="button" onClick={close}>Cancel</button>}</div>
    </form>
  );
}
