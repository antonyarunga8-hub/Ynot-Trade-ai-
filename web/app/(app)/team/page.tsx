"use client";
import { useState, type FormEvent } from "react";
import { Failed, Field, Loading, Notice, PageHead, Table } from "@/components/ui";
import { api, useApi, when } from "@/lib/api";

export default function Team() {
  const members = useApi<{ email: string; role: string; joined: string }[]>("/members");
  const [invite, setInvite] = useState<{ token: string; email: string; expiresAt: string } | null>(null);
  const [error, setError] = useState("");
  async function submit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    const form = e.currentTarget;
    setError(""); setInvite(null);
    try { setInvite(await api("/invitations", "POST", Object.fromEntries(new FormData(form)))); form.reset(); } catch (x) { setError((x as Error).message); }
  }
  return (
    <>
      <PageHead title="Team" guide="team-and-security" help="Invite people to your organization and choose what they can do. Roles are enforced by the server." />
      <div className="two">
        <form className="panel stack" onSubmit={submit}>
          <h2>Invite someone</h2>
          <Field label="Email"><input name="email" type="email" required autoComplete="off" /></Field>
          <Field label="Role"><select name="role" defaultValue="viewer"><option value="viewer">Viewer: read only</option><option value="analyst">Analyst: run backtests</option><option value="trader">Trader: paper trade</option><option value="admin">Administrator: manage all</option></select></Field>
          <button className="primary">Create invitation</button>
          {error && <Notice>{error}</Notice>}
          {invite && <div className="notice ok" role="status"><p>Email sending is not set up, so pass this code to {invite.email} yourself. It is shown once and works until {when(invite.expiresAt)}.</p><code>{invite.token}</code></div>}
        </form>
        <section className="panel stack"><h2>Members</h2>
          {members.error && <Failed error={members.error} retry={members.reload} />}
          {!members.data && !members.error && <Loading what="members" />}
          {members.data && <Table label="Members"><thead><tr><th>Email</th><th>Role</th><th>Joined</th></tr></thead><tbody>{members.data.map((m) => <tr key={m.email}><td>{m.email}</td><td>{m.role}</td><td>{when(m.joined)}</td></tr>)}</tbody></Table>}
        </section>
      </div>
    </>
  );
}
