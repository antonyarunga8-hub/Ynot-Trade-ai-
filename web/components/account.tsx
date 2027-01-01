"use client";
import { useEffect, useState, type FormEvent } from "react";
import { Failed, Field, Loading, Notice, useCan } from "@/components/ui";
import { api, useApi } from "@/lib/api";

type Item = { id: string; name: string };
/** Returns the selected paper account, plus a picker or a "create your first account" form. */
export function useAccount() {
  const list = useApi<Item[]>("/paper/accounts");
  const [chosen, choose] = useState<string | null>(null);
  useEffect(() => { choose(localStorage.account ?? null); }, []);
  const id = list.data?.find((a) => a.id === chosen)?.id ?? list.data?.[0]?.id ?? null;
  const pick = (v: string) => { localStorage.account = v; choose(v); };
  const picker = id && <label className="row small">Account <select style={{ width: "auto" }} value={id} onChange={(e) => pick(e.target.value)}>{list.data!.map((a) => <option key={a.id} value={a.id}>{a.name}</option>)}</select></label>;
  const gate = list.error ? <Failed error={list.error} retry={list.reload} /> : !list.data ? <Loading what="accounts" /> : !id ? <Create done={(v) => { pick(v); void list.reload(); }} /> : null;
  return { id, picker, gate };
}

function Create({ done }: { done: (id: string) => void }) {
  const can = useCan("trade");
  const [error, setError] = useState("");
  if (!can) return <p className="panel">There is no paper account yet. Ask a trader or administrator to create one.</p>;
  async function submit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    try { done((await api<{ id: string }>("/paper/accounts", "POST", Object.fromEntries(new FormData(e.currentTarget)))).id); } catch (x) { setError((x as Error).message); }
  }
  return (
    <form className="panel stack" style={{ maxWidth: 420 }} onSubmit={submit}>
      <h2>Create your first paper account</h2>
      <Field label="Account name"><input name="name" required maxLength={60} defaultValue="Main" /></Field>
      <Field label="Starting cash (simulated USD)" hint="Between 100 and 1,000,000."><input name="startingCash" type="number" min={100} max={1000000} step="0.01" required defaultValue={10000} /></Field>
      {error && <Notice>{error}</Notice>}
      <button className="primary">Create account</button>
    </form>
  );
}
