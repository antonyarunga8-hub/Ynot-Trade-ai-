"use client";
import Link from "next/link";
import { usePathname } from "next/navigation";
import { useEffect, type ReactNode } from "react";
import { AlertsContext, Failed, Loading, Logo, MeContext } from "@/components/ui";
import { api, useApi, type Alerts, type Me, type Status } from "@/lib/api";

const pages = [["/markets", "Markets"], ["/trade", "Paper trading"], ["/backtests", "Backtests"], ["/strategies", "Strategies"], ["/models", "AI models"], ["/bots", "Bots"], ["/alerts", "Alerts"], ["/risk", "Risk limits"], ["/academy", "Academy"], ["/team", "Team", "org.manage"], ["/audit", "Audit log", "audit.read"], ["/help", "Help"]];
const states: Record<string, string> = { NotContacted: "not contacted yet", Connected: "connected", ProviderUnavailable: "unavailable" };

/** Shows each new alert once per browser, and only if the person turned notifications on. */
function announce({ items }: Alerts) {
  const seen = Number(localStorage.announced ?? 0), newest = items[0]?.id ?? 0;
  if (newest <= seen) return;
  localStorage.announced = newest;
  if (localStorage.notify !== "on" || !("Notification" in window) || Notification.permission !== "granted") return;
  try {
    for (const a of items.filter((x) => x.unread && x.id > seen)) new Notification(`${a.source}: ${a.severity.toLowerCase()} alert`, { body: a.message, tag: `ynot-${a.id}`, icon: "/app-icon-192.png" });
  } catch { /* Some phones allow notifications only from installed apps. The list still shows the alert. */ }
}

export default function Shell({ children }: { children: ReactNode }) {
  const path = usePathname();
  const { data: me, error, reload } = useApi<Me>("/me");
  const { data: status } = useApi<Status>("/market/status", 4_000);
  const alerts = useApi<Alerts>("/alerts?take=10", 15_000, true);
  useEffect(() => { if (alerts.data) announce(alerts.data); }, [alerts.data]);
  if (!me) return <main className="notfound"><Logo />{error ? <Failed error={error} retry={reload} /> : <Loading what="your workspace" />}</main>;
  const theme = () => {
    const next = document.documentElement.dataset.theme === "light" ? "dark" : "light";
    document.documentElement.dataset.theme = next;
    localStorage.theme = next;
  };
  return (
    <MeContext.Provider value={me}>
      <div className="shell">
        <div className="rail">
          <Link className="brand" href="/markets"><Logo /></Link>
          <nav aria-label="Main">
            {pages.filter(([, , need]) => !need || me.permissions.includes(need)).map(([href, label]) => <Link key={href} href={href} aria-current={path.startsWith(href) ? "page" : undefined}>{label}{href === "/alerts" && !!alerts.data?.unread && <> <span className="count">{alerts.data.unread} new</span></>}</Link>)}
          </nav>
          <div className="who small">
            <span>{me.organization}</span><span>{me.email} ({me.role})</span>
            <button className="link" onClick={theme}>Switch theme</button>
            <button className="link" onClick={async () => { await api("/auth/logout", "POST").catch(() => {}); location.href = "/"; }}>Sign out</button>
          </div>
        </div>
        <div>
          <div className="simbar"><span>Simulated money. No order here reaches a broker.</span>{status && <span>{status.provider}: {states[status.state] ?? status.state}{status.lastError ? ` (${status.lastError})` : ""}</span>}</div>
          <main><AlertsContext.Provider value={alerts.reload}>{children}</AlertsContext.Provider></main>
        </div>
      </div>
    </MeContext.Provider>
  );
}
