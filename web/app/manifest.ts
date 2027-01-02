import type { MetadataRoute } from "next";

export default function manifest(): MetadataRoute.Manifest {
  return {
    name: "Ynot Trade AI", short_name: "Ynot Trade", description: "Crypto market research, strategy testing and paper trading.", start_url: "/markets", display: "standalone", background_color: "#081426", theme_color: "#081426",
    icons: [{ src: "/app-icon-192.png", sizes: "192x192", type: "image/png" }, { src: "/app-icon-512.png", sizes: "512x512", type: "image/png" }, { src: "/app-icon-maskable.png", sizes: "512x512", type: "image/png", purpose: "maskable" }],
  };
}
