"use client";
import { useEffect, useState } from "react";
import { PriceChart } from "@/components/charts";
import { Failed, Loading, PageHead } from "@/components/ui";
import { money, num, timeframes, useApi, type CandleSet, type Instrument, type Quote } from "@/lib/api";

function Age({ iso }: { iso: string }) {
  const [now, tick] = useState(() => Date.now());
  useEffect(() => { const t = setInterval(() => tick(Date.now()), 1000); return () => clearInterval(t); }, []);
  const s = Math.max(0, Math.round((now - Date.parse(iso)) / 1000));
  return <span className={s > 30 ? "down" : undefined}>{s > 30 ? `Stale, ${s} seconds old` : `${s} s old`}</span>;
}

export default function Markets() {
  const [symbol, setSymbol] = useState("BTC-USD");
  const [granularity, setGranularity] = useState(3600);
  const instruments = useApi<Instrument[]>("/market/instruments");
  const quote = useApi<Quote>(`/market/${symbol}/quote`, 3_000);
  const candles = useApi<CandleSet>(`/market/${symbol}/candles?granularity=${granularity}&bars=300`, 60_000);
  const q = quote.data, set = candles.data;
  return (
    <>
      <PageHead title="Markets" guide="markets" help="See the current price and closed price bars for each market. Every price shows its source and age. If the provider stops responding, you see that instead of an old or made-up number.">
        <div className="tabs" role="group" aria-label="Market">{(instruments.data ?? []).map((i) => <button key={i.symbol} aria-pressed={i.symbol === symbol} onClick={() => setSymbol(i.symbol)}>{i.symbol}</button>)}</div>
      </PageHead>
      {instruments.error && <Failed error={instruments.error} retry={instruments.reload} />}
      <section className="panel stack">
        {quote.error && <Failed error={quote.error} retry={quote.reload} />}
        {!q && !quote.error && <Loading what="price" />}
        {q && (
          <div className="row spread">
            <div><div className="price">{money(q.last)}</div><p className="small">{symbol} last trade, {q.status.toLowerCase()} from {q.source}, <Age iso={q.asOf} /></p></div>
            <dl className="facts">
              <div><dt>Bid</dt><dd>{money(q.bid)}</dd></div><div><dt>Ask</dt><dd>{money(q.ask)}</dd></div>
              <div><dt>RSI (14)</dt><dd>{num(set?.indicators.rsi14.at(-1), 1)}</dd></div><div><dt>ATR (14)</dt><dd>{num(set?.indicators.atr14.at(-1))}</dd></div>
            </dl>
          </div>
        )}
        <div className="row spread">
          <div className="tabs" role="group" aria-label="Timeframe">{Object.entries(timeframes).map(([g, label]) => <button key={g} aria-pressed={+g === granularity} onClick={() => setGranularity(+g)}>{label}</button>)}</div>
          <p className="small"><span className="swatch" style={{ background: "var(--sim)" }} />20-bar average <span className="swatch" style={{ background: "var(--focus)", marginLeft: 12 }} />50-bar average</p>
        </div>
        {candles.error && <Failed error={candles.error} retry={candles.reload} />}
        {!set && !candles.error && <Loading what="price history" />}
        {set && <><PriceChart set={set} label={`${symbol} price bars, ${timeframes[granularity]}`} />
          <p className="small">{set.candles.length} closed bars from {set.source}. {set.missing > 0 ? `The provider has no data for ${set.missing} bars. They are left out.` : "No bars are missing."} RSI and ATR use closed bars only. Chart times are in UTC.</p></>}
      </section>
    </>
  );
}
