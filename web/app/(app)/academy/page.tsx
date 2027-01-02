"use client";
import Link from "next/link";
import { Attempts, heading, state } from "@/components/academy";
import { Failed, Loading, PageHead } from "@/components/ui";
import { useApi, type AcademyOverview } from "@/lib/api";

export default function Academy() {
  const { data, error, reload } = useApi<AcademyOverview>("/academy");
  const steps = data ? [...data.lessons.map((l) => ({ ...l, href: `/academy/${l.slug}`, note: `Level ${l.level} topics, about ${l.minutes} minutes` })),
    { slug: "practical", title: "Practical: a planned trade", href: "/academy/practical", note: "Level 4 topics, on your paper account", progress: data.practical }] : [];
  const passed = steps.filter((s) => s.progress.status === "Passed").length;
  const next = steps.find((s) => s.progress.status !== "Passed");
  return (
    <>
      <PageHead title="Trading Academy" guide="academy" help="Short lessons, each with a check that opens the next one. The server marks every answer, and a check has new numbers each time. Only you can see your progress." />
      {error && <Failed error={error} retry={reload} />}{!data && !error && <Loading what="lessons" />}
      {data && <>
        <section className="panel stack">
          <h2>Risk, position sizing and costs</h2>
          <p>{passed === steps.length ? "You have finished this course." : `${passed} of ${steps.length} steps passed.`}</p>
          <progress value={passed} max={steps.length} aria-label="Steps passed" />
          {next && <p>Next: <Link href={next.href}>{next.title}</Link></p>}
          {next && next.progress.revise.length > 0 && <p>Revise first: {next.progress.revise.map((s, i) => <span key={s}>{i > 0 && "; "}<Link href={`${next.href}#${heading(s)}`}>{s}</Link></span>)}</p>}
        </section>
        <ol className="steps">
          {steps.map((s) => (
            <li key={s.slug} className="panel row spread">
              <div><h3><Link href={s.href}>{s.title}</Link></h3><p className="small">{s.note}</p></div>
              <div><p className={s.progress.status === "Passed" ? "up" : "muted"}>{state[s.progress.status]}</p><Attempts of={s.progress} short /></div>
            </li>))}
        </ol>
        <p className="small">This is the first course. The plan has eight levels, from 0 to 7, and this course covers only some topics of levels 0, 1 and 4. There are no certificates yet. The lessons were drafted with AI and checked against their sources. No trading professional has reviewed them yet. They are education, not financial advice.</p>
      </>}
    </>
  );
}
