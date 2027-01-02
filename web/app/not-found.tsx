import Link from "next/link";
import { Logo } from "@/components/ui";

export const metadata = { title: "Page not found" };

export default function NotFound() {
  return <main className="notfound"><Logo /><h1>Page not found</h1><p>The address may be wrong, or the page may have moved.</p><Link href="/markets">Go to Markets</Link></main>;
}
