"use client";
import { useState } from "react";
import { Field } from "@/components/ui";
import type { Spec } from "@/lib/api";

export const describe = (s: Spec) => s.kind === "Model" ? "AI model" : (s.kind === "SmaCross" ? `Averages ${s.fast}/${s.slow}` : `RSI ${s.rsiPeriod}, ${s.rsiBuyBelow}/${s.rsiSellAbove}`);

/** Reads the fields below from a submitted form. */
export const readSpec = (f: Record<string, string>) =>
  f.kind === "SmaCross" ? { kind: f.kind, fast: f.fast, slow: f.slow } : { kind: f.kind, rsiPeriod: f.rsiPeriod, rsiBuyBelow: f.rsiBuyBelow, rsiSellAbove: f.rsiSellAbove };

export function StrategyFields({ initial }: { initial?: Spec }) {
  const [kind, setKind] = useState(initial?.kind ?? "SmaCross");
  const n = (name: keyof Spec, label: string, value: number) => <Field label={label}><input name={name} type="number" step="1" required defaultValue={initial?.[name] ?? value} /></Field>;
  return (
    <>
      <Field label="Strategy type" hint={kind === "SmaCross" ? "Holds while the fast average is above the slow one." : "Buys when RSI falls below one level and sells above another."}>
        <select name="kind" value={kind} onChange={(e) => setKind(e.target.value)}><option value="SmaCross">Moving average cross</option><option value="RsiReversion">RSI reversion</option></select>
      </Field>
      {kind === "SmaCross" ? <div className="pair">{n("fast", "Fast average", 20)}{n("slow", "Slow average", 50)}</div>
        : <>{n("rsiPeriod", "RSI length", 14)}<div className="pair">{n("rsiBuyBelow", "Buy below", 30)}{n("rsiSellAbove", "Sell above", 55)}</div></>}
    </>
  );
}
