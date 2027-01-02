// Fails when a guide is missing a required section, a link is broken, a page has no guide, a screenshot is missing from the index,
// or a logo or image file is not really in its stated format.
import { existsSync, readdirSync, readFileSync } from "node:fs";
import path from "node:path";

const root = path.join(import.meta.dirname, ".."), problems = [];
const walk = (d) => readdirSync(d, { withFileTypes: true }).flatMap((e) => (e.isDirectory() ? walk(path.join(d, e.name)) : path.join(d, e.name)));
const sections = ["Who this is for", "Before you start", "Steps", "Controls", "What to expect", "Common errors", "Troubleshooting", "Security and privacy", "Questions", "Related guides"];
for (const file of [...["README.md", "CONTRIBUTING.md", "SECURITY.md"].map((f) => path.join(root, f)), ...walk(path.join(root, "docs")), ...walk(path.join(root, "assets"))].filter((f) => f.endsWith(".md"))) {
  const text = readFileSync(file, "utf8"), name = path.relative(root, file);
  const targets = [...text.matchAll(/\]\(([^)#\s]+)[^)]*\)/g), ...text.matchAll(/(?:src|srcset|href)="([^"#]+)"/g)].map((m) => m[1]);
  for (const target of targets) {
    if (/^https?:/.test(target)) continue;
    const full = path.resolve(path.dirname(file), target);
    if (!existsSync(full)) problems.push(`${name}: broken link ${target}`);
  }
  if (!name.replaceAll("\\", "/").startsWith("docs/user-guides/") || name.endsWith("README.md")) continue;
  for (const s of sections) if (!text.includes(`\n## ${s}\n`)) problems.push(`${name}: missing section "${s}"`);
  if (!/Applies to version .+ Last reviewed .+\./.test(text)) problems.push(`${name}: missing version or review date`);
  if (!/!\[[^\]]{15,}\]\(/.test(text)) problems.push(`${name}: needs a screenshot with descriptive alt text`);
}
const shots = path.join(root, "assets", "screenshots"), index = readFileSync(path.join(shots, "SCREENSHOT_INDEX.md"), "utf8");
const readme = readFileSync(path.join(root, "README.md"), "utf8");
for (const f of walk(shots).filter((f) => !f.endsWith(".md"))) {
  const name = path.relative(shots, f).replaceAll("\\", "/"), row = index.split("\n").find((l) => l.includes(`](${name})`));
  if (!f.endsWith(".jpg")) problems.push(`${name}: screenshots must be .jpg`);
  if (!row) problems.push(`${name}: not in the screenshot index`);
  else if (/\| Yes \|\s*$/.test(row) !== readme.includes(`assets/screenshots/${name}`)) problems.push(`${name}: the index is wrong about its use in the README`);
}

// Image files must really be what their extension says.
const kinds = {
  ".jpg": (b) => b.length > 5_000 && b.readUInt16BE(0) === 0xffd8 && b.readUInt16BE(b.length - 2) === 0xffd9 && !b.subarray(0, 4096).includes("Exif"),
  ".png": (b) => b.subarray(0, 8).toString("hex") === "89504e470d0a1a0a" && b.subarray(-8, -4).toString() === "IEND",
  ".ico": (b) => b.readUInt32LE(0) === 0x10000 && Array.from({ length: b.readUInt16LE(4) }, (_, i) => b.readUInt32LE(6 + 16 * i + 12)).every((at) => b.subarray(at + 1, at + 4).toString() === "PNG"),
  ".svg": (b) => /^<svg [^>]*viewBox="[\d. -]+"[^>]*>.*<\/svg>\s*$/s.test(b) && !/<(script|text|image)|NaN|undefined|href=/.test(b),
};
const brand = path.join(root, "assets", "brand"), web = path.join(root, "web");
for (const f of [...walk(path.join(root, "assets")), ...walk(path.join(web, "app")), ...walk(path.join(web, "public"))])
  if (kinds[path.extname(f)]?.(readFileSync(f)) === false) problems.push(`${path.relative(root, f)}: not a valid ${path.extname(f)} file`);
for (const name of ["logo-primary.svg", "logo-primary.png", "logo-primary.jpg", "logo-primary-dark.svg", "logo-primary-dark.png", "logo-stacked.svg", "logo-stacked-dark.svg", "logo-symbol.svg", "logo-symbol-dark.svg", "logo-symbol.png",
  "logo-monochrome.svg", "logo-monochrome-white.svg", "app-icon.svg", "app-icon.png", "favicon.svg", "favicon.ico", "social-profile.jpg", "social-preview.jpg", "brand-presentation.jpg"])
  if (!existsSync(path.join(brand, name))) problems.push(`assets/brand/${name}: missing`);
for (const [a, b] of [["favicon.ico", "app/favicon.ico"], ["favicon.svg", "app/icon.svg"], ["social-preview.jpg", "app/opengraph-image.jpg"]])
  if (!readFileSync(path.join(brand, a)).equals(readFileSync(path.join(web, b)))) problems.push(`web/${b}: differs from assets/brand/${a}. Run scripts/brand-assets.mjs.`);
for (const [, icon] of readFileSync(path.join(web, "app", "manifest.ts"), "utf8").matchAll(/src: "([^"]+)"/g))
  if (!existsSync(path.join(web, "public", icon))) problems.push(`manifest icon ${icon}: missing`);
for (const f of walk(path.join(root, "web", "app")).filter((f) => f.endsWith("page.tsx")))
  for (const [, slug] of readFileSync(f, "utf8").matchAll(/guide="([a-z-]+)"/g))
    if (!existsSync(path.join(root, "docs", "user-guides", `${slug}.md`))) problems.push(`${path.relative(root, f)}: guide ${slug} does not exist`);
if (problems.length) { console.error(problems.join("\n")); process.exit(1); }
console.log("Documentation and image checks passed.");
