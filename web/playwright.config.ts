import { readFileSync } from "node:fs";
import path from "node:path";
import { defineConfig, devices } from "@playwright/test";

const { ConnectionStrings: c } = JSON.parse(readFileSync("../.local/appsettings.json", "utf8"));
const db = (s: string) => s.replace("Database=ynot;", "Database=ynot_e2e;");

const python = path.resolve("../ml/.venv", process.platform === "win32" ? "Scripts/python.exe" : "bin/python");

/** Runs the real API, database and web app, with live prices from the provider. It needs internet access. */
export default defineConfig({
  testDir: "e2e", workers: 1, timeout: 180_000, expect: { timeout: 45_000 }, reporter: "list",
  use: { baseURL: "http://localhost:3100", ...devices["Desktop Chrome"], viewport: { width: 1360, height: 900 } },
  webServer: [
    { command: `"${python}" -m uvicorn trainer:app --app-dir ../ml --host 127.0.0.1 --port 8190`, url: "http://127.0.0.1:8190/health", timeout: 180_000 },
    { command: "node e2e/reset-db.mjs && dotnet run --project ../src/Ynot.Api --no-launch-profile", url: "http://localhost:5180/health/ready", timeout: 180_000, stdout: "pipe",
      env: { ASPNETCORE_ENVIRONMENT: "Development", ASPNETCORE_URLS: "http://localhost:5180", Trainer__Url: "http://127.0.0.1:8190/", ConnectionStrings__App: db(c.App), ConnectionStrings__Migrator: db(c.Migrator) } },
    { command: "npx next build && npx next start -p 3100", url: "http://localhost:3100", timeout: 240_000, env: { YNOT_API_URL: "http://localhost:5180" } },
  ],
});
