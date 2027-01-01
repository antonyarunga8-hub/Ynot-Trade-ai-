// Fails when a guide is missing a required section, a link is broken, a page has no guide, or a screenshot is not a real JPEG.
import { existsSync, readdirSync, readFileSync } from "node:fs";
import path from "node:path";

const root = path.join(import.meta.dirname, ".."), problems = [];
const walk = (d) => readdirSync(d, { withFileTypes: true }).flatMap((e) => (e.isDirectory() ? walk(path.join(d, e.name)) : path.join(d, e.name)));
const sections = ["Who this is for", "Before you start", "Steps", "Controls", "What to expect", "Common errors", "Troubleshooting", "Security and privacy", "Questions", "Related guides"];
const used = new Set();
for (const file of [path.join(root, "README.md"), ...walk(path.join(root, "docs")).filter((f) => f.endsWith(".md"))]) {
  const text = readFileSync(file, "utf8"), name = path.relative(root, file);
  for (const [, target] of text.matchAll(/\]\(([^)#\s]+)[^)]*\)/g)) {
    if (/^https?:/.test(target)) continue;
    const full = path.resolve(path.dirname(file), target);
    if (!existsSync(full)) problems.push(`${name}: broken link ${target}`);
    used.add(full);
  }
  if (!name.replaceAll("\\", "/").startsWith("docs/guides/")) continue;
  for (const s of sections) if (!text.includes(`\n## ${s}\n`)) problems.push(`${name}: missing section "${s}"`);
  if (!/Applies to version .+ Last reviewed .+\./.test(text)) problems.push(`${name}: missing version or review date`);
  if (!/!\[[^\]]{15,}\]\(/.test(text)) problems.push(`${name}: needs a screenshot with descriptive alt text`);
}
for (const f of walk(path.join(root, "docs", "visual-guides"))) {
  const b = readFileSync(f);
  if (!(b[0] === 0xff && b[1] === 0xd8 && b.at(-2) === 0xff && b.at(-1) === 0xd9 && b.length > 10_000)) problems.push(`${path.relative(root, f)}: not a complete JPEG`);
  if (!used.has(f)) problems.push(`${path.relative(root, f)}: not used in any guide`);
}
for (const f of walk(path.join(root, "web", "app")).filter((f) => f.endsWith("page.tsx")))
  for (const [, slug] of readFileSync(f, "utf8").matchAll(/guide="([a-z-]+)"/g))
    if (!existsSync(path.join(root, "docs", "guides", `${slug}.md`))) problems.push(`${path.relative(root, f)}: guide ${slug} does not exist`);
if (problems.length) { console.error(problems.join("\n")); process.exit(1); }
console.log("Documentation checks passed.");
