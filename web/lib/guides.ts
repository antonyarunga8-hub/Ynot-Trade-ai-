import { readdir, readFile } from "node:fs/promises";
import path from "node:path";

const root = path.join(process.cwd(), "..", "docs", "user-guides");
export async function guide(slug: string) {
  if (!/^[a-z-]+$/.test(slug)) return null;
  return readFile(path.join(root, `${slug}.md`), "utf8").catch(() => null);
}
export async function guides() {
  const files = (await readdir(root)).filter((f) => f.endsWith(".md") && f !== "README.md").sort();
  return Promise.all(files.map(async (f) => ({ slug: f.slice(0, -3), title: (await readFile(path.join(root, f), "utf8")).match(/^# (.+)$/m)?.[1] ?? f })));
}
