import type { NextConfig } from "next";

const api = process.env.YNOT_API_URL ?? "http://localhost:5080";
const dev = process.env.NODE_ENV === "development";

const config: NextConfig = {
  poweredByHeader: false,
  turbopack: { root: __dirname },
  // The browser only talks to this origin, so the session cookie stays first-party.
  rewrites: async () => [{ source: "/api/:path*", destination: `${api}/api/:path*` }],
  headers: async () => [{
    source: "/:path*",
    headers: [
      { key: "Content-Security-Policy", value: `default-src 'self'; script-src 'self' 'unsafe-inline'${dev ? " 'unsafe-eval'" : ""}; style-src 'self' 'unsafe-inline'; img-src 'self' data:; connect-src 'self'${dev ? " ws:" : ""}; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'` },
      { key: "X-Content-Type-Options", value: "nosniff" },
      { key: "Referrer-Policy", value: "same-origin" },
      { key: "Permissions-Policy", value: "camera=(), microphone=(), geolocation=()" },
    ],
  }],
};
export default config;
