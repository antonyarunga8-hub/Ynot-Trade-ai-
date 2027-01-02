# Brand guidelines

![Logo, its construction, variations, icon sizes and colours](../../assets/brand/brand-presentation.jpg)

## Identity

Ynot Trade AI helps people test trading ideas with evidence before money is at stake. It should look calm, exact and honest. The line to remember is **question every signal**.

## Logo

The symbol is the letter Y with a ring on its right arm. In circuit diagrams, a ring at an output means NOT, so the mark reads "Y-NOT". The symbol is also the first letter of the name. Do not place it beside a second Y.

It is drawn on a 96-unit grid. The Y is 72 units high with a 15-unit stem, and the ring sits on the axis of the right arm with a 3.5-unit gap.

| File in `assets/brand` | Use |
| --- | --- |
| `logo-primary.svg`, `.png`, `.jpg` | Main horizontal logo, for light backgrounds |
| `logo-primary-dark.svg`, `.png` | The same, for dark backgrounds |
| `logo-stacked.svg`, `logo-stacked-dark.svg` | Narrow spaces |
| `logo-symbol.svg`, `.png`, `logo-symbol-dark.svg` | Small spaces where the name is already shown |
| `logo-monochrome.svg`, `logo-monochrome-white.svg` | One-colour printing and engraving |
| `app-icon.svg`, `.png` | Application icon, 1024 pixels |
| `favicon.svg`, `favicon.ico` | Browser tabs. The ring is thicker, for 32 pixels and below. |
| `social-profile.jpg`, `social-preview.jpg` | Social accounts and link previews |

`scripts/brand-assets.mjs` is the source of truth. It writes every file, including the copies the web app needs. Change the script, never an exported file:

```powershell
node scripts/brand-assets.mjs
```

### Space and size

- Keep clear space around the logo equal to the ring's full width.
- Smallest sizes: horizontal logo 110 pixels wide, stacked logo 56 pixels wide, symbol 16 pixels using the favicon file.

### Do not

- Recolour, stretch, tilt, outline or add effects
- Remove or move the ring, or use it alone as the logo
- Retype the name in another typeface
- Place the colour logo on a photo or a mid-tone background. Use the one-colour version.

## Colour

| Name | Value | Role |
| --- | --- | --- |
| Midnight navy | `#081426` | Dark background, text on light |
| Deep blue | `#102B50` | Icon background, large dark areas |
| Electric blue | `#287BFA` | The ring and main buttons |
| Ice blue | `#A8D5FF` | Links and focus on dark |
| Clean white | `#F4F7FC` | Light background, text on dark |
| Teal | `#0D9B91` | Reserved accent for illustrations and print |

The app's own shades are in `web/app/globals.css`:

| Role | Dark | Light |
| --- | --- | --- |
| Background | `#081426` | `#F4F7FC` |
| Panel | `#0D1F3A` | `#FFFFFF` |
| Raised surface | `#15325C` | `#E4ECF7` |
| Border | `#24426E` | `#C6D4E8` |
| Text | `#F4F7FC` | `#081426` |
| Quiet text | `#9DB4D0` | `#48607F` |
| Links and focus | `#A8D5FF` | `#1A5CC8` |

Yellow always means simulated, green means up and coral means down. Never use them for decoration.

## Accessibility

- Text needs a contrast of at least 4.5 to 1. Logos and control outlines need 3 to 1.
- Electric blue reaches only 3.7 on white. Do not use it for text there. Use `#1A5CC8`.
- Text on an electric blue button is navy (4.7), not white (3.7).
- Never rely on colour alone. Gains and losses also carry a sign.
- The browser tests check every main page against WCAG 2.1 AA with axe.

## Typography

Archivo is the only typeface, under the SIL Open Font License. Headings use weight 650 at 88% width. Body text is regular at 15 pixels. Figures have equal widths so columns line up. Logo letters are outlines and need no font.

## Interface and icons

- Show the horizontal logo once per screen: in the sidebar, on the sign-in page, and on loading and error pages.
- The app uses words in its navigation, not icons. If icons are added, use simple outlines and never the company symbol for a function.
- The dark theme is the default. Both themes use the same logo, which takes its colour from the theme.

## Screenshots

- Capture real screens only, with `SNAPSHOTS=1` and the browser tests. Never draw or edit one.
- Use 1360 by 900 pixels for desktop, and 375 by 812 at double density for phones.
- Show test accounts only, on `example.test` addresses.
- Add each file to the [screenshot index](../../assets/screenshots/SCREENSHOT_INDEX.md).

## Platforms

The web app has a favicon, an Apple touch icon, a maskable Android icon, an install manifest and a link preview image. There are no native Android, iOS, Windows, macOS or Linux apps yet. Start from `app-icon.svg` when one is built.

## Social media

Use `social-profile.jpg` as the picture and `social-preview.jpg` for links. Describe only what works today, and never show simulated results as real profit.
