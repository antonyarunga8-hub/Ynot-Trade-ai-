// Generates every logo file from the one definition below. Run from the project folder: node scripts/brand-assets.mjs
import { copyFileSync, mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { createRequire } from "node:module";
import path from "node:path";

const root = path.join(import.meta.dirname, ".."), out = path.join(root, "assets", "brand");
const { chromium } = createRequire(path.join(root, "web", "package.json"))("@playwright/test");
const word = JSON.parse(readFileSync(path.join(out, "wordmark.json"), "utf8"));
const c = { navy: "#081426", deep: "#102B50", blue: "#287BFA", ice: "#A8D5FF", white: "#F4F7FC", teal: "#0D9B91" };
const web = "../../web"; // files the web framework needs in fixed places
const n = (v) => +v.toFixed(2);

// The symbol, on a 96-unit grid. Cap line y=14, baseline y=86. The ring sits on the axis of the right arm.
const axis = [0.535, -0.845], across = [0.845, 0.535], centre = [74, 15];
function symbol(ink, ring, { radius = 12.5, width = 7.5 } = {}) {
  const cut = centre.map((v, i) => v - axis[i] * (radius + 3.5));
  const corner = (side) => across.map((a, i) => n(cut[i] + side * a * 7.2)).join(" ");
  return `<path fill="${ink}" d="M10 14H27L46 44L${corner(-1)}L${corner(1)}L53.5 59V86H38.5V59Z"/><circle cx="74" cy="15" r="${n(radius - width / 2)}" fill="none" stroke="${ring}" stroke-width="${width}"/>`;
}
const bold = { radius: 14, width: 9 }; // for icons of 32 pixels and below
const size = 72 / (word.capHeight / word.unitsPerEm), wide = (w, s = size) => (w.width / 1000) * s;
const text = (w, x, base, ink, s = size) => [...w.text].map((ch, i) => (ch === " " ? "" : `<path fill="${ink}" transform="translate(${n(x + (w.x[i] / 1000) * s)} ${base}) scale(${+(s / 1000).toFixed(5)} ${-+(s / 1000).toFixed(5)})" d="${w.glyphs[ch]}"/>`)).join("");
const svg = (x, y, w, h, body, title = "Ynot Trade AI") => `<svg xmlns="http://www.w3.org/2000/svg" viewBox="${n(x)} ${n(y)} ${n(w)} ${n(h)}" role="img" aria-label="${title}"><title>${title}</title>${body}</svg>\n`;

const NOT = 76.5, TRADE = NOT + wide(word.bold) + 20;
const horizontal = (ink, ring) => svg(10, 2, TRADE + wide(word.light) - 14, 85.5, symbol(ink, ring) + text(word.bold, NOT, 86, ink) + text(word.light, TRADE, 86, ink));
// Stacked: the second line is scaled to match the width of the first.
const first = NOT + wide(word.bold) - 12, small = (size * (first + 1)) / wide(word.light);
const stacked = (ink, ring) => svg(10, 2, first, 152, symbol(ink, ring) + text(word.bold, NOT, 86, ink) + text(word.light, 9, 152, ink, small));
const alone = (ink, ring, style) => svg(0, -4, 97, 97, symbol(ink, ring, style));
const tile = (style, corner = 28, scale = 0.98) => svg(0, 0, 128, 128, `<rect width="128" height="128" rx="${corner}" fill="${c.deep}"/><g transform="translate(${n(64 - 48.25 * scale)} ${n(64 - 44.25 * scale)}) scale(${scale})">${symbol(c.white, c.blue, style)}</g>`);

const files = {
  "logo-primary.svg": horizontal(c.navy, c.blue), "logo-primary-dark.svg": horizontal(c.white, c.blue),
  "logo-stacked.svg": stacked(c.navy, c.blue), "logo-stacked-dark.svg": stacked(c.white, c.blue),
  "logo-symbol.svg": alone(c.navy, c.blue), "logo-symbol-dark.svg": alone(c.white, c.blue),
  "logo-monochrome.svg": horizontal("#000000", "#000000"), "logo-monochrome-white.svg": horizontal("#FFFFFF", "#FFFFFF"),
  "app-icon.svg": tile(), "favicon.svg": tile(bold, 28, 1.14),
};
for (const [name, data] of Object.entries(files)) writeFileSync(path.join(out, name), data);

writeFileSync(path.join(out, web, "app/icon.svg"), files["favicon.svg"]);
const inline = horizontal("currentColor", "var(--brand)");
writeFileSync(path.join(out, web, "components/logo-art.ts"), `// Written by scripts/brand-assets.mjs. Do not edit.\nexport const box = "${inline.match(/viewBox="([^"]+)"/)[1]}";\nexport const art = \`${inline.replace(/^.*<\/title>|<\/svg>\s*$/g, "")}\`;\n`);
mkdirSync(path.join(out, web, "public"), { recursive: true });

const browser = await chromium.launch();
const page = await browser.newPage();
async function raster(name, source, width, height, { background, pad = 0 } = {}) {
  await page.setViewportSize({ width, height });
  await page.setContent(`<style>*{margin:0}body{width:${width}px;height:${height}px;display:grid;place-items:center;background:${background ?? "transparent"}}svg{width:${width - 2 * pad}px;height:${height - 2 * pad}px}</style>${source}`);
  const data = await page.screenshot(name.endsWith(".jpg") ? { type: "jpeg", quality: 92 } : { omitBackground: !background });
  if (!name.startsWith("-")) writeFileSync(path.join(out, name), data);
  return data;
}
const ratio = (s) => { const [, , w, h] = s.match(/viewBox="([^"]+)"/)[1].split(" ").map(Number); return w / h; };
const high = 240;
await raster("logo-primary.png", files["logo-primary.svg"], Math.round(high * ratio(files["logo-primary.svg"])), high);
await raster("logo-primary-dark.png", files["logo-primary-dark.svg"], Math.round(high * ratio(files["logo-primary-dark.svg"])), high);
await raster("logo-primary.jpg", files["logo-primary.svg"], 1600, 500, { background: c.white, pad: 110 });
await raster("logo-symbol.png", files["logo-symbol.svg"], 512, 512);
await raster("app-icon.png", files["app-icon.svg"], 1024, 1024);
for (const s of [192, 512]) await raster(`${web}/public/app-icon-${s}.png`, files["app-icon.svg"], s, s);
await raster(`${web}/public/app-icon-maskable.png`, tile(undefined, 0, 0.8), 512, 512); // Android crops this to a circle or other shape
await raster(`${web}/app/apple-icon.png`, tile(undefined, 0), 180, 180); // iOS rounds the corners itself
await raster("social-profile.jpg", tile(undefined, 0, 0.8), 800, 800);

// An ICO file is a small directory followed by PNG images.
const sizes = [16, 32, 48], images = [];
for (const s of sizes) images.push(await raster("-", files["favicon.svg"], s, s));
const head = Buffer.alloc(6 + 16 * sizes.length);
head.writeUInt16LE(1, 2); head.writeUInt16LE(sizes.length, 4);
let offset = head.length;
images.forEach((d, i) => { const at = 6 + 16 * i; head[at] = head[at + 1] = sizes[i]; head.writeUInt16LE(1, at + 4); head.writeUInt16LE(32, at + 6); head.writeUInt32LE(d.length, at + 8); head.writeUInt32LE(offset, at + 12); offset += d.length; });
writeFileSync(path.join(out, "favicon.ico"), Buffer.concat([head, ...images]));

// Sheets use the same files and typeface as the product.
const font = `@font-face{font-family:Archivo;src:url(data:font/woff2;base64,${readFileSync(path.join(root, "web/node_modules/@fontsource-variable/archivo/files/archivo-latin-wdth-normal.woff2")).toString("base64")});font-weight:100 900;font-stretch:62% 125%}`;
async function sheet(name, width, height, css, body) {
  await page.setViewportSize({ width, height });
  await page.setContent(`<style>${font}*{box-sizing:border-box;margin:0}body{font-family:Archivo;width:${width}px;height:${height}px;${css}</style>${body}`);
  await page.evaluate(() => document.fonts.ready);
  writeFileSync(path.join(out, name), await page.screenshot({ type: "jpeg", quality: 92 }));
}
await sheet("social-preview.jpg", 1280, 640, `background:${c.navy};color:${c.white};display:grid;align-content:center;padding:0 110px;gap:44px}svg{width:820px}p{font-size:34px;line-height:1.35;color:${c.ice};max-width:26em}`,
  `${files["logo-primary-dark.svg"]}<p>Crypto market research, strategy testing and paper trading, behind an independent risk engine.</p>`);

const light = (hex) => { const v = [1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16) / 255).map((x) => (x <= 0.04045 ? x / 12.92 : ((x + 0.055) / 1.055) ** 2.4)); return 0.2126 * v[0] + 0.7152 * v[1] + 0.0722 * v[2]; };
const contrast = (a, b) => { const [x, y] = [light(a), light(b)].sort((p, q) => q - p); return ((x + 0.05) / (y + 0.05)).toFixed(1); };
const swatch = (label, hex) => `<div style="background:${hex};color:${light(hex) > 0.2 ? c.navy : c.white}"><b>${label}</b><span>${hex}</span><span>${contrast(hex, c.navy)} on navy, ${contrast(hex, c.white)} on white</span></div>`;
// The standard drawing of a NOT gate: a triangle with a ring at its output.
const gate = `<svg viewBox="0 0 230 100" width="330"><path d="M0 50H50M172 50H230" stroke="${c.ice}" stroke-width="4"/><path d="M50 10V90L132 50Z" fill="none" stroke="${c.ice}" stroke-width="4" stroke-linejoin="round"/><circle cx="152" cy="50" r="16" fill="none" stroke="${c.blue}" stroke-width="9"/></svg>`;
const grid = `<svg viewBox="-4 -6 104 100" width="400"><g stroke="${c.ice}" stroke-opacity=".35" stroke-width=".4"><path d="M-4 14H100M-4 86H100M38.5 -6V94M53.5 -6V94M46 59.2L87 -5.5M0 -6"/><circle cx="74" cy="15" r="16" fill="none"/></g>${symbol(c.white, c.blue)}</svg>`;
await sheet("brand-presentation.jpg", 1800, 2240, `background:${c.white};color:${c.navy}}
  section{display:grid;grid-auto-flow:column;grid-auto-columns:1fr}section>div{padding:56px;display:flex;flex-direction:column;justify-content:center;gap:28px;min-width:0}.dark{background:${c.navy};color:${c.white}}.deep{background:${c.deep};color:${c.white}}
  h2{font-size:32px;font-weight:650;font-stretch:88%}p{font-size:22px;line-height:1.45;max-width:34em}.row{display:flex;gap:36px;align-items:center}.mid{align-items:center}.sw{padding:0!important;gap:0!important;flex-direction:row!important}.sw>div{flex:1;padding:36px 28px;height:210px;display:flex;flex-direction:column;justify-content:end;gap:6px;font-size:17px}.sw b{font-size:22px}`,
  `<section style="height:520px"><div class="dark mid"><div style="width:1080px">${files["logo-primary-dark.svg"]}</div></div></section>
  <section style="height:520px;grid-auto-columns:auto"><div class="deep"><h2>Where the ring comes from</h2><p>In circuit diagrams, a small ring at the output means NOT. Ynot puts that ring on its Y, because the product questions every signal before it acts.</p>${gate}</div><div class="deep mid">${grid}</div></section>
  <section style="height:400px"><div class="mid"><div style="width:470px">${files["logo-primary.svg"]}</div></div><div class="mid"><div style="width:250px">${files["logo-stacked.svg"]}</div></div><div class="mid"><div style="width:470px">${files["logo-monochrome.svg"]}</div></div></section>
  <section style="height:280px"><div class="dark"><div class="row" style="justify-content:center">${[[160, "app-icon.svg"], [96, "app-icon.svg"], [64, "app-icon.svg"], [32, "favicon.svg"], [16, "favicon.svg"]].map(([s, f]) => `<div style="width:${s}px;height:${s}px">${files[f]}</div>`).join("")}<div style="width:130px;margin-left:60px">${files["logo-symbol-dark.svg"]}</div><div style="width:220px;margin-left:60px">${files["logo-stacked-dark.svg"]}</div></div></div></section>
  <section style="height:210px"><div class="sw">${swatch("Midnight navy", c.navy)}${swatch("Deep blue", c.deep)}${swatch("Electric blue", c.blue)}${swatch("Ice blue", c.ice)}${swatch("Clean white", c.white)}${swatch("Teal", c.teal)}</div></section>
  <section style="height:310px"><div><p style="font-size:64px;line-height:1.1;font-weight:680;font-stretch:84%">Question every signal.</p><p>Archivo is the only typeface. Headings are semibold and slightly narrow. Text is regular, with figures of equal width so columns line up.</p></div></section>`);
copyFileSync(path.join(out, "social-preview.jpg"), path.join(out, web, "app/opengraph-image.jpg"));
copyFileSync(path.join(out, "favicon.ico"), path.join(out, web, "app/favicon.ico"));
await browser.close();
console.log(`Wrote the brand files to ${path.relative(process.cwd(), out)}`);
