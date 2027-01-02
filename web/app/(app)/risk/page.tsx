"use client";
import { useState, type FormEvent } from "react";
import { useAccount } from "@/components/account";
import { Failed, Field, Loading, Notice, PageHead, useCan } from "@/components/ui";
import { api, useApi, when, type Account, type Policy } from "@/lib/api";

const fields: [Exclude<keyof Policy, "killSwitch">, string, string, number][] = [
  ["maxOrderNotional", "Largest order (USD)", "Value of a single order.", 1000000], ["maxPositionNotional", "Largest position (USD)", "Value held in one market, with open buys.", 5000000],
  ["maxGrossExposure", "Largest total exposure (USD)", "Value across all markets, with open buys.", 10000000], ["maxOpenPositions", "Most open positions", "Markets held at once.", 50],
  ["maxDailyLoss", "Daily loss limit (USD)", "Blocks buying while the loss for the UTC day is this large.", 1000000], ["maxDrawdownPct", "Drawdown limit (%)", "Blocks buying this far below the peak value.", 50],
  ["maxOrdersPerMinute", "Most orders per minute", "Counts refused orders too.", 60], ["maxQuoteAgeSeconds", "Oldest usable price (seconds)", "Older prices are refused.", 120],
];

export default function Risk() {
  const { id, picker, gate } = useAccount();
  return (
    <>
      <PageHead title="Risk limits" guide="risk-limits" help="These limits apply to every order on the account. Nothing can skip them. You can tighten or loosen a limit within system bounds, but you cannot switch one off.">{picker}</PageHead>
      {gate ?? <Limits key={id} id={id!} />}
    </>
  );
}

function Limits({ id }: { id: string }) {
  const { data: a, error, reload } = useApi<Account>(`/paper/accounts/${id}`);
  const manage = useCan("risk.manage"), trade = useCan("trade");
  const [message, setMessage] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  if (!a) return error ? <Failed error={error} retry={reload} /> : <Loading what="limits" />;
  const on = a.risk.policy.killSwitch;
  async function run(work: () => Promise<void>, text: string) {
    try { await work(); setMessage({ kind: "ok", text }); } catch (x) { setMessage({ kind: "error", text: (x as Error).message }); }
    await reload();
  }
  function save(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    const body = { ...Object.fromEntries(new FormData(e.currentTarget)), version: a!.risk.version };
    void run(() => api(`/paper/accounts/${id}/risk-policy`, "PUT", body), "Limits saved.");
  }
  return (
    <>
      <section className="panel row spread">
        <div><h2>Kill switch is {on ? "on" : "off"}</h2><p className="muted">{on ? "Every order is refused." : "Turning it on cancels open orders, including stops, refuses new ones and pauses this account's bot. Positions stay as they are."}</p></div>
        {on ? manage && <button onClick={() => run(() => api(`/paper/accounts/${id}/kill-switch`, "PUT", { on: false }), "Trading is allowed again.")}>Allow trading again</button>
          : trade && <button className="danger" onClick={() => run(() => api(`/paper/accounts/${id}/kill-switch`, "PUT", { on: true }), "Kill switch is on. Open orders were cancelled.")}>Stop all trading</button>}
      </section>
      {message && <Notice kind={message.kind}>{message.text}</Notice>}
      <form className="panel stack" onSubmit={save} key={a.risk.version}>
        <h2>Limits for {a.name}</h2>
        <fieldset disabled={!manage} style={{ border: 0, margin: 0, padding: 0, display: "grid", gap: 16, gridTemplateColumns: "repeat(auto-fill, minmax(230px, 1fr))" }}>
          {fields.map(([key, label, hint, max]) => <Field key={key} label={label} hint={`${hint} Up to ${max.toLocaleString("en-US")}.`}><input name={key} type="number" min={1} max={max} step={key === "maxDrawdownPct" ? "0.01" : "1"} required defaultValue={a.risk.policy[key]} /></Field>)}
        </fieldset>
        {manage ? <button className="primary" style={{ justifySelf: "start" }}>Save limits</button> : <p className="muted">Only an owner or administrator can change limits.</p>}
        <p className="small">Version {a.risk.version}, changed {when(a.risk.updatedAt)}.</p>
      </form>
    </>
  );
}
