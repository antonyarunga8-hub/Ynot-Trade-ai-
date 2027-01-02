"use client";
import { Logo } from "@/components/ui";

export default function Broken({ reset }: { reset: () => void }) {
  return <main className="notfound"><Logo /><h1>This page stopped working</h1><p>Nothing was changed by this error. Try again, or reload the page if it happens twice.</p><button className="primary" onClick={reset}>Try again</button></main>;
}
