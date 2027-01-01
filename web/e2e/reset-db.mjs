// Recreates the throwaway end-to-end database, so these tests never touch development data.
import { readFileSync } from "node:fs";
import pg from "pg";

const { ConnectionStrings: c } = JSON.parse(readFileSync(new URL("../../.local/appsettings.json", import.meta.url), "utf8"));
const parts = Object.fromEntries(c.TestAdmin.split(";").map((p) => p.split("=")));
const client = new pg.Client({ host: parts.Host, port: +parts.Port, user: parts.Username, password: parts.Password, database: "postgres" });
await client.connect();
await client.query("DROP DATABASE IF EXISTS ynot_e2e WITH (FORCE)");
await client.query("CREATE DATABASE ynot_e2e OWNER ynot_owner");
await client.end();
