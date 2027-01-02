"use client";
import Link from "next/link";
import { createContext, useContext, useEffect, type ReactNode } from "react";
import { art, box } from "@/components/logo-art";
import type { ApiError, Me } from "@/lib/api";

export const MeContext = createContext<Me | null>(null);
/** Refreshes the unread count in the menu. */
export const AlertsContext = createContext<() => void>(() => {});
export const useMe = () => useContext(MeContext)!;
export const useCan = (permission: string) => useMe().permissions.includes(permission);

/** Takes its colours from the theme. The drawing comes from scripts/brand-assets.mjs. */
export const Logo = () => <svg className="logo" viewBox={box} role="img" aria-label="Ynot Trade AI" dangerouslySetInnerHTML={{ __html: art }} />;

export function PageHead({ title, guide, help, children }: { title: string; guide: string; help: ReactNode; children?: ReactNode }) {
  useEffect(() => { document.title = `${title} | Ynot Trade AI`; }, [title]);
  return (
    <header className="page-head">
      <div className="row"><h1>{title}</h1>{children}</div>
      <details className="help"><summary>About this page</summary><div>{help} <Link href={`/help/${guide}`}>Read the full guide</Link></div></details>
    </header>
  );
}
export const Notice = ({ kind = "error", children }: { kind?: "error" | "ok" | "warn"; children: ReactNode }) => <p className={`notice ${kind}`} role={kind === "error" ? "alert" : "status"}>{children}</p>;
export const Loading = ({ what }: { what: string }) => <p className="muted" role="status">Loading {what}…</p>;
export const Failed = ({ error, retry }: { error: ApiError; retry: () => void }) => <div className="notice error" role="alert">{error.message} <button className="link" onClick={retry}>Try again</button></div>;
/** Wide tables scroll inside their own box, which keyboard users can reach. */
export const Table = ({ label, children }: { label: string; children: ReactNode }) => <div className="scroll" role="region" aria-label={label} tabIndex={0}><table>{children}</table></div>;
export function Field({ label, hint, children }: { label: string; hint?: string; children: ReactNode }) {
  return <label className="field"><span>{label}</span>{children}{hint && <small>{hint}</small>}</label>;
}
