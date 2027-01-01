"use client";
import { useRef, useState, type FormEvent } from "react";
import { useAccount } from "@/components/account";
import { Failed, Field, Loading, Notice, PageHead, Table, useCan } from "@/components/ui";
import { api, ApiError, money, num, qty, signed, tone, useApi, when, type Account, type Instrument, type Order, type Quote } from "@/lib/api";

export default function Trade() {
  const { id, picker, gate } = useAccount();
  return (
    <>
      <PageHead title="Paper trading" guide="paper-trading" help="Practise placing orders with simulated money against real prices. The risk engine checks every order first and tells you why when it refuses one.">{picker}</PageHead>
      {gate ?? <Desk key={id} id={id!} />}
    </>
  );
}

function Desk({ id }: { id: string }) {
  const account = useApi<Account>(`/paper/accounts/${id}`, 5_000);
  const orders = useApi<Order[]>(`/paper/accounts/${id}/orders`, 5_000);
  const can = useCan("trade");
  const [error, setError] = useState("");
  const a = account.data;
  const refresh = () => { void account.reload(); void orders.reload(); };
  async function cancel(o: Order) { setError(""); try { await api(`/paper/accounts/${id}/orders/${o.id}`, "DELETE"); } catch (x) { setError((x as Error).message); } refresh(); }
  if (!a) return account.error ? <Failed error={account.error} retry={account.reload} /> : <Loading what="account" />;
  return (
    <>
      {account.error && <Failed error={account.error} retry={account.reload} />}
      {a.risk.policy.killSwitch && <Notice kind="warn">The kill switch is on, so every order is refused. An owner or administrator can turn it off under Risk limits.</Notice>}
      {!a.valuationReliable && <Notice kind="warn">Some positions have no fresh price, so account value is unknown and buying is blocked.</Notice>}
      <dl className="facts panel">
        <div><dt>Account value</dt><dd>{money(a.equity)}</dd></div><div><dt>Cash</dt><dd>{money(a.cash)}</dd></div>
        <div><dt>Today</dt><dd className={tone(a.dayPnl)}>{signed(a.dayPnl)}</dd></div><div><dt>Below peak</dt><dd>{num(a.drawdownPct, 2, "%")}</dd></div><div><dt>In positions</dt><dd>{money(a.exposure)}</dd></div>
      </dl>
      <div className={can ? "two" : "stack"}>
        {can && <Ticket account={a} done={refresh} />}
        <div className="stack">
          <section className="panel stack"><h2>Positions</h2>
            {a.positions.length === 0 ? <p className="muted">No positions. A filled buy order shows up here.</p> : (
              <Table label="Positions"><thead><tr><th>Market</th><th className="n">Quantity</th><th className="n">Average cost</th><th className="n">Bid</th><th className="n">Value</th><th className="n">Unrealized</th></tr></thead>
                <tbody>{a.positions.map((p) => <tr key={p.symbol}><td>{p.symbol}</td><td className="n">{qty(p.quantity)}</td><td className="n">{money(p.averageCost)}</td><td className="n">{money(p.bid)}</td><td className="n">{money(p.marketValue)}</td><td className={`n ${tone(p.unrealizedPnl)}`}>{signed(p.unrealizedPnl)}</td></tr>)}</tbody></Table>)}
          </section>
          <section className="panel stack"><h2>Orders</h2>
            {error && <Notice>{error}</Notice>}
            {orders.error && <Failed error={orders.error} retry={orders.reload} />}
            {!orders.data && !orders.error && <Loading what="orders" />}
            {orders.data?.length === 0 && <p className="muted">No orders yet.</p>}
            {!!orders.data?.length && (
              <Table label="Orders"><thead><tr><th>Time</th><th>Order</th><th>Status</th><th className="n">Fill price</th><th className="n">Fee</th><th className="n">Realized</th><th><span className="small">Action</span></th></tr></thead>
                <tbody>{orders.data.map((o) => (
                  <tr key={o.id}><td>{when(o.createdAt)}</td><td>{o.side} {qty(o.quantity)} {o.symbol}{o.limitPrice != null && ` at ${money(o.limitPrice)}`}</td>
                    <td>{o.status}{o.reasons.map((r) => <div key={r.code} className="small">{r.message}</div>)}</td>
                    <td className="n">{num(o.fillPrice)}</td><td className="n">{num(o.fee)}</td><td className={`n ${tone(o.realizedPnl)}`}>{o.side === "Sell" ? signed(o.realizedPnl) : "–"}</td>
                    <td>{o.status === "Open" && can ? <button className="link" onClick={() => cancel(o)}>Cancel</button> : "–"}</td></tr>))}</tbody></Table>)}
          </section>
        </div>
      </div>
    </>
  );
}

function Ticket({ account, done }: { account: Account; done: () => void }) {
  const [symbol, setSymbol] = useState("BTC-USD");
  const [side, setSide] = useState("Buy");
  const [type, setType] = useState("Market");
  const [quantity, setQuantity] = useState("");
  const [limit, setLimit] = useState("");
  const [busy, setBusy] = useState(false);
  const [result, setResult] = useState<{ order?: Order; error?: string }>({});
  const instruments = useApi<Instrument[]>("/market/instruments");
  const quote = useApi<Quote>(`/market/${symbol}/quote`, 3_000);
  // The ID stays the same until the server answers, so a retry after a dropped connection cannot trade twice.
  const pending = useRef<{ id: string; body: string } | null>(null);
  const price = type === "Limit" ? Number(limit) : side === "Buy" ? quote.data?.ask : quote.data?.bid;
  const value = price && Number(quantity) > 0 ? price * Number(quantity) : null;

  async function submit(e: FormEvent) {
    e.preventDefault();
    const order = { symbol, side, type, quantity, limitPrice: type === "Limit" ? limit : null };
    const body = JSON.stringify(order);
    if (pending.current?.body !== body) pending.current = { id: crypto.randomUUID(), body };
    setBusy(true); setResult({});
    try { setResult({ order: await api<Order>(`/paper/accounts/${account.id}/orders`, "POST", { ...order, clientOrderId: pending.current.id }) }); pending.current = null; }
    catch (x) { const error = x as ApiError; if (error.status >= 400 && error.status < 500) pending.current = null; setResult({ error: error.message }); }
    setBusy(false); done();
  }
  const o = result.order;
  return (
    <form className="panel stack" onSubmit={submit}>
      <h2>New paper order</h2>
      <div className="pair" role="group" aria-label="Side">{["Buy", "Sell"].map((s) => <button type="button" key={s} className={side === s ? "primary" : ""} aria-pressed={side === s} onClick={() => setSide(s)}>{s}</button>)}</div>
      <Field label="Market"><select value={symbol} onChange={(e) => setSymbol(e.target.value)}>{(instruments.data ?? []).map((i) => <option key={i.symbol}>{i.symbol}</option>)}</select></Field>
      <p className="small">{quote.error ? quote.error.message : quote.data ? `Bid ${money(quote.data.bid)}, ask ${money(quote.data.ask)}` : "Loading price…"}</p>
      <Field label="Order type" hint={type === "Market" ? "Fills now at the current price." : "Waits until the market reaches your price or better."}><select value={type} onChange={(e) => setType(e.target.value)}><option>Market</option><option>Limit</option></select></Field>
      <Field label={`Quantity (${symbol.split("-")[0]})`}><input inputMode="decimal" pattern="[0-9]*\.?[0-9]+" title="A number such as 0.05" required value={quantity} onChange={(e) => setQuantity(e.target.value)} /></Field>
      {type === "Limit" && <Field label="Limit price (USD)"><input inputMode="decimal" pattern="[0-9]*\.?[0-9]+" title="A number such as 45000" required value={limit} onChange={(e) => setLimit(e.target.value)} /></Field>}
      <p className="small">{value ? `About ${money(value)}, plus ${money(value * account.assumptions.feeRate)} in fees.` : `Simulated fee ${num(account.assumptions.feeRate * 100, 2)}% and slippage ${num(account.assumptions.slippageRate * 100, 2)}%.`}</p>
      <button className="primary" disabled={busy}>{busy ? "Checking risk limits…" : `Place paper ${side.toLowerCase()} order`}</button>
      {result.error && <Notice>{result.error}</Notice>}
      {o && (o.status === "Rejected" ? <Notice>Order refused. {o.reasons.map((r) => r.message).join(" ")}</Notice> : <Notice kind="ok">{o.status === "Filled" ? `Simulated fill at ${money(o.fillPrice)}.` : "Order is open and waiting for your price."}</Notice>)}
    </form>
  );
}
