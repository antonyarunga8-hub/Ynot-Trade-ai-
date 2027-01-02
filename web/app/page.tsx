"use client";
import { useEffect, useState, type FormEvent } from "react";
import { Field, Logo, Notice } from "@/components/ui";
import { api } from "@/lib/api";

export default function Door() {
  const [mode, setMode] = useState<"login" | "register" | "join">("login");
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  useEffect(() => { api("/me").then(() => location.replace("/markets"), () => {}); }, []);

  async function submit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    const f = Object.fromEntries(new FormData(e.currentTarget));
    setBusy(true); setError("");
    try { await api(mode === "login" ? "/auth/login" : "/auth/register", "POST", f); location.href = "/markets"; }
    catch (x) { setError((x as Error).message); setBusy(false); }
  }
  return (
    <main className="door" style={{ padding: 0, maxWidth: "none", gap: 0 }}>
      <div>
        <Logo />
        <h1>Test a trading idea before it costs you</h1>
        <p style={{ maxWidth: "56ch" }}>Ynot Trade AI pairs real crypto prices with simulated money. Trading with real money is not available.</p>
        <ul style={{ margin: 0, paddingLeft: 20 }}>
          <li>Chart BTC, ETH and SOL with data from Coinbase Exchange.</li>
          <li>Backtest on stored history, with fees, spread and slippage counted.</li>
          <li>Train AI models and see whether they beat simple rules on unseen prices.</li>
          <li>Paper trade behind risk limits that every order must pass.</li>
        </ul>
        <p className="small">Trading carries a high risk of loss. Nothing here is financial advice.</p>
      </div>
      <section>
        <h2>{mode === "login" ? "Sign in" : mode === "register" ? "Create an organization" : "Join with an invitation"}</h2>
        <form onSubmit={submit}>
          <Field label="Email"><input name="email" type="email" autoComplete="email" required /></Field>
          <Field label="Password" hint={mode === "login" ? undefined : "At least 12 characters."}>
            <input name="password" type="password" required minLength={mode === "login" ? 1 : 12} maxLength={128} autoComplete={mode === "login" ? "current-password" : "new-password"} />
          </Field>
          {mode === "register" && <Field label="Organization name"><input name="organizationName" required maxLength={100} autoComplete="organization" /></Field>}
          {mode === "join" && <Field label="Invitation code" hint="Your administrator gives you this code."><input name="invitationToken" required autoComplete="off" /></Field>}
          {error && <Notice>{error}</Notice>}
          <button className="primary" disabled={busy}>{mode === "login" ? "Sign in" : mode === "register" ? "Create organization" : "Join"}</button>
        </form>
        <div className="row">
          {(["login", "register", "join"] as const).filter((m) => m !== mode).map((m) => (
            <button key={m} className="link" onClick={() => { setMode(m); setError(""); }}>{m === "login" ? "Sign in" : m === "register" ? "Create an organization" : "Use an invitation"}</button>
          ))}
        </div>
      </section>
    </main>
  );
}
