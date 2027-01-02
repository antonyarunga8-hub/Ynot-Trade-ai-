"use client";
import Link from "next/link";
import { useContext, useEffect, useState } from "react";
import { AlertsContext, Failed, Loading, Notice, PageHead, Table } from "@/components/ui";
import { api, useApi, when, type Alerts } from "@/lib/api";

export default function AlertsPage() {
  const { data, error, reload } = useApi<Alerts>("/alerts", 10_000);
  const refreshCount = useContext(AlertsContext);
  const [failed, setFailed] = useState("");
  const read = async () => {
    setFailed("");
    try { await api("/alerts/read", "POST", { upTo: data!.items[0].id }); } catch (x) { setFailed((x as Error).message); }
    void reload(); refreshCount();
  };
  return (
    <>
      <PageHead title="Alerts" guide="alerts" help="Problems with your bots and paper accounts: a bot that paused, could not decide or had an order refused, and loss limits that are close or reached. Everyone in your organization sees the same alerts, and each person marks them as read for themselves.">
        {!!data?.unread && <button className="primary" onClick={read}>Mark all as read</button>}
      </PageHead>
      {failed && <Notice>{failed}</Notice>}
      <Browser />
      <section className="panel">
        {error && <Failed error={error} retry={reload} />}{!data && !error && <Loading what="alerts" />}
        {data?.items.length === 0 && <p className="muted">No alerts. Problems with bots and loss limits will appear here.</p>}
        {!!data?.items.length && <Table label="Alerts"><thead><tr><th>Time</th><th>Level</th><th>Bot or account</th><th>What happened</th></tr></thead>
          <tbody>{data.items.map((a) => (
            <tr key={a.id} className={a.unread ? "unread" : ""}><td style={{ whiteSpace: "nowrap" }}>{when(a.at)}</td>
              <td style={{ whiteSpace: "nowrap" }}><span className={a.severity === "Critical" ? "down" : ""}>{a.severity}</span>{a.unread && ", new"}</td>
              <td>{a.botId ? <Link href={`/bots?bot=${a.botId}`}>{a.source}</Link> : a.source}</td><td>{a.message}</td></tr>))}</tbody></Table>}
        {data?.items.length === 100 && <p className="small">Showing the latest 100.</p>}
      </section>
    </>
  );
}

/** Off until the person turns it on. The choice is kept in this browser only. */
function Browser() {
  const [state, set] = useState<"on" | "off" | "denied" | null>(null);
  const check = () => set(!("Notification" in window) ? null : Notification.permission === "denied" ? "denied" : Notification.permission === "granted" && localStorage.notify === "on" ? "on" : "off");
  useEffect(check, []);
  if (!state) return null;
  const turn = async (on: boolean) => { if (on) await Notification.requestPermission(); localStorage.notify = on ? "on" : "off"; check(); };
  return (
    <p className="row small">
      {state === "denied" ? "Your browser blocks notifications from this site. You can allow them in the browser's site settings."
        : state === "on" ? <>Browser notifications are on while the app is open in a tab. <button className="link" onClick={() => turn(false)}>Turn off</button></>
        : <>Get a browser notification for new alerts while the app is open in a tab. <button className="link" onClick={() => turn(true)}>Turn on</button></>}
    </p>
  );
}
