import Link from "next/link";
import { guides } from "@/lib/guides";

export const metadata = { title: "Help" };

export default async function Help() {
  const list = await guides();
  return (
    <>
      <h1>Help</h1>
      <ul className="panel stack" style={{ listStyle: "none", margin: 0 }}>{list.map((g) => <li key={g.slug}><Link href={`/help/${g.slug}`}>{g.title}</Link></li>)}</ul>
    </>
  );
}
