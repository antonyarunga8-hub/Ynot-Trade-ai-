"use client";
import { useState, type FormEvent } from "react";
import { describe, readSpec, StrategyFields } from "@/components/strategy";
import { Failed, Field, Loading, Notice, PageHead, Table, useCan } from "@/components/ui";
import { api, useApi, when, type Strategy } from "@/lib/api";

export default function Strategies() {
  const list = useApi<Strategy[]>("/strategies");
  const can = useCan("research");
  const [editing, edit] = useState<Strategy | null>(null);
  const [message, setMessage] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  async function submit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    const form = e.currentTarget, f = Object.fromEntries(new FormData(form)) as Record<string, string>;
    try {
      if (editing) { const { version } = await api<{ version: number }>(`/strategies/${editing.id}/versions`, "POST", { spec: readSpec(f) }); setMessage({ kind: "ok", text: `Saved ${editing.name} version ${version}. Bots keep the version they already use.` }); }
      else { await api("/strategies", "POST", { name: f.name, spec: readSpec(f) }); setMessage({ kind: "ok", text: `Saved ${f.name} version 1.` }); }
      edit(null); form.reset();
    } catch (x) { setMessage({ kind: "error", text: (x as Error).message }); }
    void list.reload();
  }
  return (
    <>
      <PageHead title="Strategies" guide="strategies" help="Save trading rules under a name. Each change becomes a new version and old versions stay as they were, so you always know which rules a bot follows." />
      <div className={can ? "two" : "stack"}>
        {can && (
          <form className="panel stack" onSubmit={submit} key={editing?.id ?? "new"}>
            <h2>{editing ? `New version of ${editing.name}` : "New strategy"}</h2>
            {!editing && <Field label="Name"><input name="name" required maxLength={60} /></Field>}
            <StrategyFields initial={editing?.versions[0].spec} />
            <div className="row"><button className="primary">{editing ? "Save version" : "Save strategy"}</button>{editing && <button type="button" onClick={() => edit(null)}>Cancel</button>}</div>
            {message && <Notice kind={message.kind}>{message.text}</Notice>}
          </form>
        )}
        <div className="stack">
          {list.error && <Failed error={list.error} retry={list.reload} />}
          {!list.data && !list.error && <Loading what="strategies" />}
          {list.data?.length === 0 && <p className="panel muted">No strategies yet. Test some settings under Backtests, then save them here.</p>}
          {list.data?.map((s) => (
            <section className="panel stack" key={s.id}>
              <div className="row spread"><h2>{s.name}</h2>{can && s.versions[0].spec.kind !== "Model" && <button onClick={() => { edit(s); setMessage(null); }}>Add a version</button>}</div>
              <Table label={`Versions of ${s.name}`}><thead><tr><th>Version</th><th>Rules</th><th>Saved</th></tr></thead><tbody>{s.versions.map((v) => <tr key={v.id}><td>{v.version}</td><td>{describe(v.spec)}</td><td>{when(v.createdAt)}</td></tr>)}</tbody></Table>
            </section>))}
        </div>
      </div>
    </>
  );
}
