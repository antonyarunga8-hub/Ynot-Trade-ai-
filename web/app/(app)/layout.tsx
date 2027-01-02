"use client";
import Link from "next/link";
import { usePathname } from "next/navigation";
import type { ReactNode } from "react";
import { Failed, Loading, Logo, MeContext } from "@/components/ui";
import { api, useApi, type Me, type Status } from "@/lib/api";

const pages = [["/markets", "Markets"], ["/trade", "Paper trading"], ["/backtests", "Backtests"], ["/strategies", "Strategies"], ["/models", "AI models"], ["/bots", "Bots"], ["/risk", "Risk limits"], ["/team", "Team", "org.manage"], ["/audit", "Audit log", "audit.read"], ["/help", "Help"]];
const states: Record<string, string> = { NotContacted: "not contacted yet", Connected: "connected", ProviderUnavailable: "unavailable" };

export default function Shell({ children }: { children: ReactNode }) {
  const path = usePathname();
  const { data: me, error, reload } = useApi<Me>("/me");
  const { data: status } = useApi<Status>("/market/status", 4_000);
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
            {pages.filter(([, , need]) => !need || me.permissions.includes(need)).map(([href, label]) => <Link key={href} href={href} aria-current={path.startsWith(href) ? "page" : undefined}>{label}</Link>)}
          </nav>
          <div className="who small">
            <span>{me.organization}</span><span>{me.email} ({me.role})</span>
            <button className="link" onClick={theme}>Switch theme</button>
            <button className="link" onClick={async () => { await api("/auth/logout", "POST").catch(() => {}); location.href = "/"; }}>Sign out</button>
          </div>
        </div>
        <div>
          <div className="simbar"><span>Simulated money. No order here reaches a broker.</span>{status && <span>{status.provider}: {states[status.state] ?? status.state}{status.lastError ? ` (${status.lastError})` : ""}</span>}</div>
          <main>{children}</main>
        </div>
      </div>
    </MeContext.Provider>
  );
}
