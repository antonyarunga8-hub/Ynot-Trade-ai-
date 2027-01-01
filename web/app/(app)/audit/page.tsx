"use client";
import { Failed, Loading, PageHead, Table } from "@/components/ui";
import { useApi, when } from "@/lib/api";

export default function Audit() {
  const { data, error, reload } = useApi<{ id: number; action: string; subject: string | null; detail: object; at: string; actor: string }[]>("/audit");
  return (
    <>
      <PageHead title="Audit log" guide="team-and-security" help="The latest 200 recorded actions in your organization. The application can add entries but has no permission to change or delete them." />
      <section className="panel">
        {error && <Failed error={error} retry={reload} />}{!data && !error && <Loading what="audit log" />}
        {data && <Table label="Audit log"><thead><tr><th>Time</th><th>Who</th><th>Action</th><th>Details</th></tr></thead>
          <tbody>{data.map((l) => <tr key={l.id}><td style={{ whiteSpace: "nowrap" }}>{when(l.at)}</td><td>{l.actor}</td><td>{l.action}</td><td><code>{l.subject} {JSON.stringify(l.detail) !== "{}" && JSON.stringify(l.detail)}</code></td></tr>)}</tbody></Table>}
      </section>
    </>
  );
}
