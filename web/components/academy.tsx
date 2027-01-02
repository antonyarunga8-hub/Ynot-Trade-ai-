import { when, type Progress } from "@/lib/api";

/** The link target of a section heading in a lesson. */
export const heading = (s: string) => s.toLowerCase().replace(/[^a-z0-9]+/g, "-").replace(/^-|-$/g, "");
export const state: Record<Progress["status"], string> = { Passed: "Passed", Open: "Not passed yet", Locked: "Check locked" };

export function Attempts({ of, short }: { of: Progress; short?: boolean }) {
  const [last] = of.attempts;
  if (!last) return null;
  if (short) return <p className="small">{of.attempts.length === 1 ? "1 attempt" : `${of.attempts.length} attempts`}, last {last.score} of {last.total}</p>;
  return (
    <details><summary>Your attempts ({of.attempts.length})</summary>
      <ul>{of.attempts.map((a) => <li key={a.attempt}>{when(a.at)}: {a.score} of {a.total}, {a.passed ? "passed" : "not passed"}</li>)}</ul></details>
  );
}
