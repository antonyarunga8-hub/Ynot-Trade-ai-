"use client";
import Link from "next/link";
import { useState, type FormEvent } from "react";
import { Attempts } from "@/components/academy";
import { Failed, Field, Loading, Notice, PageHead, useCan } from "@/components/ui";
import { api, qty, useApi, when, type PracticalMarked, type PracticalPage } from "@/lib/api";

export default function PracticalView() {
  const { data, error, reload } = useApi<PracticalPage>("/academy/practical");
  const can = useCan("trade");
  const [marked, setMarked] = useState<PracticalMarked>();
  const [failed, setFailed] = useState("");
  const [busy, setBusy] = useState(false);
  async function submit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    const body = Object.fromEntries(new FormData(e.currentTarget));
    setBusy(true); setFailed(""); setMarked(undefined);
    try { setMarked(await api<PracticalMarked>("/academy/practical", "POST", body)); } catch (x) { setFailed((x as Error).message); }
    setBusy(false); void reload();
  }
  return (
    <>
      <p><Link href="/academy">All lessons</Link></p>
      <PageHead title="Practical: a planned trade" guide="academy" help="Plan a position, trade it with simulated money, then work out what it cost. The server marks it from the orders you really placed." />
      {error && <Failed error={error} retry={reload} />}{!data && !error && <Loading what="practical" />}
      {data && <>
        <section className="guide panel">
          <h2>Your task</h2>
          <ol>
            <li>Open <Link href="/trade">Paper trading</Link> and choose an account with no open positions. Note the account value.</li>
            <li>Plan to risk {data.riskPct}% of it, with a stop {data.stopPct}% below the price you pay. Work out the position value, then the quantity. Ignore costs here.</li>
            <li>Buy that quantity in one market order.</li>
            <li>Sell the whole quantity in one market order. You don&apos;t need to wait for the stop price.</li>
            <li>In the order list, find the two fill prices and the two fees. Work out the figures below.</li>
          </ol>
          <p className="small">The account&apos;s risk limits apply as usual. An account of 10,000 fits the standard limits. Your latest finished trade is the one that counts.</p>
        </section>
        <section className="panel stack" style={{ maxWidth: "76ch" }}>
          <h2>Your figures</h2>
          {data.progress.status === "Passed" && <Notice kind="ok">You passed the practical.</Notice>}
          {data.progress.status === "Locked" ? <p>The practical opens when you have passed all four lesson checks.</p>
            : !can ? <p>Your role cannot place paper orders. Ask an owner or administrator if you need the trader role.</p>
            : !data.accounts.length ? <p>You need a paper account first. <Link href="/trade">Create one in Paper trading</Link></p>
            : <form className="stack" style={{ maxWidth: 420 }} onSubmit={submit}>
                <Field label="Account you traded in"><select name="accountId">{data.accounts.map((a) => <option key={a.id} value={a.id}>{a.name}</option>)}</select></Field>
                <Field label="Total fees (USD)" hint="Both orders together."><input name="fees" inputMode="decimal" autoComplete="off" required pattern="[0-9]*\.?[0-9]+" title="A number such as 12.03, without commas" /></Field>
                <Field label="Result from the price alone (USD)" hint="Leave fees out. Use a minus sign for a loss."><input name="priceResult" inputMode="text" autoComplete="off" required pattern="-?[0-9]*\.?[0-9]+" title="A number such as -0.45, without commas" /></Field>
                <button className="primary" disabled={busy}>{busy ? "Marking…" : "Check my trade"}</button>
              </form>}
          {failed && <Notice>{failed}</Notice>}
          {marked && <div role="status" className="stack">
            <p>{marked.passed ? "Passed." : "Not passed yet."} Marked from your {marked.symbol} trade of {qty(marked.quantity)}, sold {when(marked.soldAt)}.</p>
            <ul>{marked.checks.map((c) => <li key={c.name}><strong className={c.passed ? "up" : "down"}>{c.name}: {c.passed ? "right" : "not right"}.</strong> {(!c.passed || c.name === "Position size") && c.detail}</li>)}</ul>
          </div>}
          <Attempts of={data.progress} />
        </section>
      </>}
    </>
  );
}
