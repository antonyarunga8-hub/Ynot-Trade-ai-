"use client";
import Link from "next/link";
import { useParams } from "next/navigation";
import { useEffect, useState, type FormEvent } from "react";
import Markdown from "react-markdown";
import remarkGfm from "remark-gfm";
import { Attempts, heading } from "@/components/academy";
import { Failed, Loading, Notice } from "@/components/ui";
import { api, useApi, type LessonPage, type Marked } from "@/lib/api";

const url = (u: string) => u.replace(/^\.\.\/user-guides\/([a-z-]+)\.md$/, "/help/$1");

export default function LessonView() {
  const { slug } = useParams<{ slug: string }>();
  const { data, error, reload } = useApi<LessonPage>(`/academy/lessons/${slug}`);
  useEffect(() => {
    if (!data) return;
    document.title = `${data.title} | Ynot Trade AI`;
    // The text arrives after the page, so a link to a section has to be followed here.
    if (location.hash) document.getElementById(location.hash.slice(1))?.scrollIntoView();
  }, [data]);
  return (
    <>
      <p><Link href="/academy">All lessons</Link></p>
      {error && <Failed error={error} retry={reload} />}{!data && !error && <Loading what="lesson" />}
      {data && <>
        <article className="guide panel"><Markdown remarkPlugins={[remarkGfm]} urlTransform={url} components={{ h2: ({ children }) => <h2 id={heading(String(children))}>{children}</h2> }}>{data.body}</Markdown></article>
        <section className="guide panel" aria-labelledby="check">
          <h2 id="check">Check what you learned</h2>
          {data.questions ? <Check key={data.attempt} lesson={data} again={reload} /> : <p>This check opens when you pass the one before it. You can read the lesson now. <Link href="/academy">See all lessons</Link></p>}
          <Attempts of={data.progress} />
        </section>
      </>}
    </>
  );
}

function Check({ lesson, again }: { lesson: LessonPage; again: () => void }) {
  const [marked, setMarked] = useState<Marked>();
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  async function submit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    const form = new FormData(e.currentTarget);
    setBusy(true); setError("");
    try { setMarked(await api<Marked>(`/academy/lessons/${lesson.slug}/check`, "POST", { attempt: lesson.attempt, version: lesson.version, answers: lesson.questions!.map((_, i) => form.get(`q${i}`)) })); }
    catch (x) { setError((x as Error).message); }
    setBusy(false);
  }
  return (
    <form className="stack" onSubmit={submit}>
      <p>{lesson.progress.status === "Passed" ? "You passed this check. You can practise again, and your pass stays." : `Answer at least ${lesson.passMark} of ${lesson.questions!.length} correctly to pass. You can try as often as you like, and the questions change each time.`}</p>
      {lesson.questions!.map((q, i) => {
        const r = marked?.results[i];
        return (
          <fieldset key={i} disabled={!!marked} aria-describedby={r && `r${i}`}>
            <legend>{i + 1}. {q.text}</legend>
            {q.options ? q.options.map((o, n) => <label key={n} className="option"><input type="radio" name={`q${i}`} value={n} required />{o}</label>)
              : <label className="row">Your answer <input className="short" name={`q${i}`} inputMode="decimal" autoComplete="off" required pattern="-?[0-9]*\.?[0-9]+" title="A number such as 12.5, without commas" /> {q.unit}</label>}
            {r && <p id={`r${i}`} className="small"><strong className={r.right ? "up" : "down"}>{r.right ? "Right." : "Not right."}</strong> {r.explanation} {!r.right && <a href={`#${heading(r.section)}`}>Revise: {r.section}</a>}</p>}
          </fieldset>);
      })}
      {error && <Notice>{error} <button type="button" className="link" onClick={again}>Reload the questions</button></Notice>}
      {marked ? <>
        <Notice kind={marked.passed ? "ok" : "warn"}>{marked.score} of {marked.total} right. {marked.passed ? "You passed, and the next step is open." : `Not passed yet. Revise: ${marked.revise.join("; ")}.`}</Notice>
        <div className="row"><button type="button" onClick={again}>{marked.passed ? "Practise again" : "Try new questions"}</button><Link href="/academy">All lessons</Link></div>
      </> : <button className="primary" disabled={busy}>{busy ? "Marking…" : "Check my answers"}</button>}
    </form>
  );
}
