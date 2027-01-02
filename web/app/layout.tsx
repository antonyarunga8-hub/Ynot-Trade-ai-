import "@fontsource-variable/archivo/wdth.css";
import "./globals.css";
import type { Metadata, Viewport } from "next";
import type { ReactNode } from "react";

const description = "Crypto market research, strategy testing and paper trading, behind an independent risk engine.";
export const metadata: Metadata = {
  metadataBase: new URL(process.env.YNOT_SITE_URL ?? "http://localhost:3000"), title: { default: "Ynot Trade AI", template: "%s | Ynot Trade AI" }, description, applicationName: "Ynot Trade AI",
  openGraph: { title: "Ynot Trade AI", description, siteName: "Ynot Trade AI", type: "website" }, twitter: { card: "summary_large_image" },
};
export const viewport: Viewport = { themeColor: "#081426" };

export default function Root({ children }: { children: ReactNode }) {
  return (
    <html lang="en" data-theme="dark" suppressHydrationWarning>
      <head><script dangerouslySetInnerHTML={{ __html: `try{document.documentElement.dataset.theme=localStorage.theme==="light"?"light":"dark"}catch{}` }} /></head>
      <body>{children}</body>
    </html>
  );
}
