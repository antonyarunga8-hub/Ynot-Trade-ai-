import "@fontsource-variable/archivo/wdth.css";
import "./globals.css";
import type { Metadata } from "next";
import type { ReactNode } from "react";

export const metadata: Metadata = { title: "Ynot Trade AI", description: "Market research, backtesting and paper trading with independent risk controls." };

export default function Root({ children }: { children: ReactNode }) {
  return (
    <html lang="en" data-theme="dark" suppressHydrationWarning>
      <head><script dangerouslySetInnerHTML={{ __html: `try{document.documentElement.dataset.theme=localStorage.theme==="light"?"light":"dark"}catch{}` }} /></head>
      <body>{children}</body>
    </html>
  );
}
