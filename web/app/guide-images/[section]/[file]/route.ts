import { readFile } from "node:fs/promises";
import path from "node:path";

export async function GET(_: Request, { params }: { params: Promise<{ section: string; file: string }> }) {
  const { section, file } = await params;
  if (!/^[a-z-]+$/.test(section) || !/^[a-z0-9-]+\.jpg$/.test(file)) return new Response(null, { status: 404 });
  const image = await readFile(path.join(process.cwd(), "..", "docs", "visual-guides", section, file)).catch(() => null);
  return image ? new Response(new Uint8Array(image), { headers: { "Content-Type": "image/jpeg" } }) : new Response(null, { status: 404 });
}
