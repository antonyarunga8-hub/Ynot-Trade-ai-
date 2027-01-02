import { mkdirSync } from "node:fs";
import path from "node:path";
import AxeBuilder from "@axe-core/playwright";
import { expect, test, type Page } from "@playwright/test";

const password = crypto.randomUUID();
const email = "test.owner@example.test";

/** With SNAPSHOTS=1 the same verified states are saved as the JPEGs used in the guides. */
async function snapshot(page: Page, file: string) {
  if (!process.env.SNAPSHOTS) return;
  const target = path.join("..", "assets", "screenshots", file);
  mkdirSync(path.dirname(target), { recursive: true });
  await page.waitForTimeout(800); // let the chart finish drawing
  await page.screenshot({ path: target, type: "jpeg", quality: 85 });
}
async function accessible(page: Page) {
  const { violations } = await new AxeBuilder({ page }).withTags(["wcag2a", "wcag2aa", "wcag21aa"]).analyze();
  expect(violations.map((v) => `${v.id}: ${v.nodes.map((n) => n.target).join(" | ")}`)).toEqual([]);
}
async function signIn(page: Page) {
  await page.goto("/");
  await page.getByLabel("Email").fill(email);
  await page.getByLabel("Password").fill(password);
  await page.getByRole("button", { name: "Sign in" }).click();
  await page.waitForURL("**/markets");
}

test.describe.configure({ mode: "serial" });

test("signed-out visitors are sent to sign in, then an owner registers", async ({ page }) => {
  await page.goto("/trade");
  await page.waitForURL((u) => u.pathname === "/");
  await accessible(page);
  await snapshot(page, "authentication/sign-in.jpg");
  await page.getByRole("button", { name: "Create an organization" }).click();
  await snapshot(page, "authentication/create-organization.jpg");
  await page.getByLabel("Email").fill(email);
  await page.getByLabel("Password").fill(password);
  await page.getByLabel("Organization name").fill("Test organization");
  await page.getByRole("button", { name: "Create organization" }).click();
  await page.waitForURL("**/markets");
});

test("markets shows a live, sourced price and history", async ({ page }) => {
  await signIn(page);
  await expect(page.getByText(/last trade, live from Coinbase Exchange/)).toBeVisible();
  await expect(page.getByText(/300 closed bars|closed bars from Coinbase/)).toBeVisible();
  await expect(page.locator(".chart canvas").first()).toBeVisible();
  await expect(page.getByText("Coinbase Exchange: connected")).toBeVisible();
  await accessible(page);
  await snapshot(page, "market-research/markets.jpg");
});

test("paper orders fill, rest, and are refused with a reason", async ({ page }) => {
  await signIn(page);
  await page.getByRole("link", { name: "Paper trading" }).click();
  await page.getByRole("button", { name: "Create account" }).click();
  const order = async (quantity: string, limit?: string) => {
    await page.getByLabel("Order type").selectOption(limit ? "Limit" : "Market");
    await page.getByLabel(/^Quantity/).fill(quantity);
    if (limit) await page.getByLabel("Limit price").fill(limit);
    await page.getByRole("button", { name: "Place paper buy order" }).click();
  };
  await order("0.02");
  await expect(page.getByText(/Simulated fill at/)).toBeVisible();
  await expect(page.getByRole("region", { name: "Positions" }).getByText("0.02")).toBeVisible();
  await order("0.01", "1000");
  await expect(page.getByText("Order is open and waiting for your price.")).toBeVisible();
  await order("5");
  await expect(page.getByText(/Order refused\..*above the 10,000\.00 limit/)).toBeVisible();
  await expect(page.getByRole("region", { name: "Orders" }).getByText("Rejected")).toBeVisible();
  await accessible(page);
  await snapshot(page, "trading/paper-trading.jpg");
});

test("a backtest runs on real history and reports both parts", async ({ page }) => {
  await signIn(page);
  await page.getByRole("link", { name: "Backtests" }).click();
  await page.getByRole("button", { name: "Run backtest" }).click();
  await expect(page.getByRole("region", { name: "Backtest measures" })).toBeVisible({ timeout: 60_000 });
  await expect(page.getByText(/Data fingerprint/)).toBeVisible();
  // The whole period must be in view. Cutting off the start would misstate the result.
  await expect.poll(async () => Number(await page.locator(".chart").getAttribute("data-first-visible-bar"))).toBeLessThanOrEqual(0);
  await accessible(page);
  await snapshot(page, "ai-research/backtests.jpg");
});

test("strategies keep versions and a bot decides on live data", async ({ page }) => {
  await signIn(page);
  await page.getByRole("link", { name: "Strategies" }).click();
  await page.getByLabel("Name").fill("Trend follower");
  await page.getByRole("button", { name: "Save strategy" }).click();
  await expect(page.getByText("Saved Trend follower version 1.")).toBeVisible();
  await page.getByRole("button", { name: "Add a version" }).click();
  await page.getByRole("spinbutton", { name: "Fast average" }).fill("10");
  await page.getByRole("spinbutton", { name: "Slow average" }).fill("30");
  await page.getByRole("button", { name: "Save version" }).click();
  await expect(page.getByText("Averages 10/30")).toBeVisible();
  await expect(page.getByText("Averages 20/50")).toBeVisible();
  await accessible(page);
  await snapshot(page, "ai-research/strategies.jpg");

  await page.getByRole("link", { name: "Bots" }).click();
  for (const [name, market] of [["BTC trend", "BTC-USD"], ["ETH trend", "ETH-USD"]]) {
    await page.getByLabel("Bot name").fill(name);
    await page.getByRole("combobox", { name: /^Market/ }).selectOption(market);
    await page.getByRole("button", { name: "Create bot" }).click();
    await expect(page.getByRole("heading", { name: `${name} is stopped` })).toBeVisible();
    await page.getByRole("button", { name: "Start", exact: true }).click();
    await expect(page.getByRole("heading", { name: `${name} is running` })).toBeVisible();
    // Live prices decide the outcome, so any finished decision is correct. A problem is not.
    await expect(page.getByText(/^(Bought .* \(simulated\)\.|Signal is to stay out\. Nothing to sell\.)$/).first()).toBeVisible({ timeout: 45_000 });
    if (name === "BTC trend") await page.getByRole("button", { name: "New bot" }).click();
  }
  await accessible(page);
  await snapshot(page, "trading/bots.jpg");
  await page.getByRole("button", { name: "Pause" }).click();
  await expect(page.getByRole("heading", { name: "ETH trend is paused" })).toBeVisible();
  await page.getByRole("button", { name: "Resume" }).click();
  await page.getByRole("button", { name: "Stop", exact: true }).click();
  await expect(page.getByRole("heading", { name: "ETH trend is stopped" })).toBeVisible();
});

test("a model is trained and judged on real prices", async ({ page }) => {
  test.setTimeout(360_000);
  await signIn(page);
  await page.getByRole("link", { name: "AI models" }).click();
  await page.getByRole("button", { name: "Train and test" }).click();
  await expect(page.getByText(/Fetching prices, training and testing/)).toBeVisible();
  // Real prices decide whether it passes. Either verdict is correct, but it must match the checks shown.
  const verdict = page.getByText(/^(Approved for paper trading|Not approved: it failed)/);
  await expect(verdict).toBeVisible({ timeout: 300_000 });
  const failed = await page.getByRole("region", { name: "Checks" }).getByRole("cell", { name: "Failed", exact: true }).count();
  expect((await verdict.textContent())!.startsWith("Approved")).toBe(failed === 0);
  await expect(page.getByRole("button", { name: "Save as strategy" })).toHaveCount(failed === 0 ? 1 : 0);
  await accessible(page);
  await snapshot(page, "ai-research/ai-models.jpg");
});

test("the kill switch cancels open orders and blocks trading", async ({ page }) => {
  await signIn(page);
  await page.getByRole("link", { name: "Risk limits" }).click();
  await expect(page.getByText("Kill switch is off")).toBeVisible();
  await accessible(page);
  await snapshot(page, "risk-management/risk-limits.jpg");
  await page.getByRole("button", { name: "Stop all trading" }).click();
  await expect(page.getByText("Kill switch is on", { exact: true })).toBeVisible();
  await snapshot(page, "risk-management/kill-switch-on.jpg");
  await page.getByRole("link", { name: "Paper trading" }).click();
  await expect(page.getByText(/Cancelled by the emergency kill switch/)).toBeVisible();
  await page.getByLabel(/^Quantity/).fill("0.01");
  await page.getByRole("button", { name: "Place paper buy order" }).click();
  await expect(page.getByText(/Order refused\. The emergency kill switch is on/)).toBeVisible();
  await snapshot(page, "trading/order-refused.jpg");
});

test("team, audit and help work, in the light theme too", async ({ page }) => {
  await signIn(page);
  await page.getByRole("link", { name: "Team" }).click();
  await expect(page.getByText(email).first()).toBeVisible();
  await snapshot(page, "administration/team.jpg");
  await page.getByLabel("Email").fill("test.viewer@example.test");
  await page.getByRole("button", { name: "Create invitation" }).click();
  await expect(page.getByText(/It is shown once/)).toBeVisible();
  await accessible(page);
  await page.getByRole("link", { name: "Audit log" }).click();
  await expect(page.getByText("kill_switch.on")).toBeVisible();
  await snapshot(page, "administration/audit-log.jpg");
  await page.getByRole("button", { name: "Switch theme" }).click();
  await accessible(page);
  await page.getByRole("link", { name: "Help" }).click();
  await page.getByRole("main").getByRole("link", { name: "Risk limits" }).click(); // the guide, not the page in the menu
  await expect(page).toHaveURL(/\/help\/risk-limits$/);
  await expect(page.getByRole("heading", { name: "Risk limits", level: 1 })).toBeVisible();
  await accessible(page);
  await snapshot(page, "documentation/in-app-guide.jpg");
  await page.getByRole("link", { name: "Markets" }).first().click();
  await expect(page.locator(".price")).toBeVisible();
  await accessible(page);
  await snapshot(page, "desktop/markets-light-theme.jpg");
});

test("pages fit a phone without sideways scrolling", async ({ browser }) => {
  const page = await browser.newPage({ viewport: { width: 375, height: 812 }, deviceScaleFactor: 2 });
  await signIn(page);
  for (const url of ["/markets", "/trade", "/backtests", "/risk", "/strategies", "/models", "/bots", "/alerts", "/team", "/audit", "/help/backtests"]) {
    await page.goto(url);
    await expect(page.getByRole("heading", { level: 1 })).toBeVisible();
    await page.waitForTimeout(700);
    expect(await page.evaluate(() => document.documentElement.scrollWidth - innerWidth), url).toBeLessThanOrEqual(0);
    if (url === "/markets") await expect(page.getByText(/last trade, live from Coinbase Exchange/)).toBeVisible();
    if (url === "/markets" || url === "/bots") await snapshot(page, `mobile${url}.jpg`);
  }
  await page.close();
});

test("a paused bot raises an alert that each person can read", async ({ page }) => {
  // Headless browsers refuse real notifications, so this records what the page asks for.
  await page.addInitScript(() => {
    const shown: string[] = [];
    Object.assign(window, { shown, Notification: class { static permission = "granted"; static requestPermission = async () => "granted"; constructor(title: string, o: { body: string }) { shown.push(`${title}: ${o.body}`); } } });
  });
  await signIn(page);
  await page.getByRole("link", { name: "Alerts" }).click();
  await page.getByRole("button", { name: "Turn on" }).click();
  await expect(page.getByText("Browser notifications are on")).toBeVisible();
  await page.getByRole("link", { name: "Risk limits" }).click();
  await page.getByLabel("Account").selectOption({ label: "Bot: BTC trend" });
  await page.getByRole("button", { name: "Stop all trading" }).click();
  await expect(page.getByText("Kill switch is on", { exact: true })).toBeVisible();
  await expect(page.getByRole("link", { name: "Alerts 1 new" })).toBeVisible();
  await expect.poll(() => page.evaluate(() => (window as unknown as { shown: string[] }).shown)).toEqual(["BTC trend: critical alert: Paused by the kill switch."]);
  await page.getByRole("link", { name: "Alerts 1 new" }).click();
  await expect(page.getByRole("cell", { name: "Paused by the kill switch." })).toBeVisible();
  await accessible(page);
  await snapshot(page, "trading/alerts.jpg");
  await page.getByRole("button", { name: "Mark all as read" }).click();
  await expect(page.getByRole("link", { name: "Alerts", exact: true })).toBeVisible();
  await expect(page.getByRole("button", { name: "Mark all as read" })).toHaveCount(0);
  await page.getByRole("link", { name: "BTC trend" }).click();
  await expect(page.getByRole("heading", { name: "BTC trend is paused" })).toBeVisible();
});

test("the brand is used in every entry point", async ({ page, request }) => {
  await page.goto("/");
  await expect(page.getByRole("img", { name: "Ynot Trade AI" })).toBeVisible();
  await expect(page).toHaveTitle("Ynot Trade AI");
  const links = await page.locator('link[rel~="icon"], link[rel="apple-touch-icon"], link[rel="manifest"]').evaluateAll((all) => all.map((l) => (l as HTMLLinkElement).href));
  expect(links.length).toBeGreaterThanOrEqual(4);
  const manifest = await (await request.get("/manifest.webmanifest")).json();
  const shared = await page.locator('meta[property="og:image"]').getAttribute("content");
  for (const url of [...links, ...manifest.icons.map((i: { src: string }) => i.src), new URL(shared!).pathname]) expect((await request.get(url)).status(), url).toBe(200);
  await page.goto("/no-such-page");
  await expect(page.getByRole("heading", { name: "Page not found" })).toBeVisible();
  await expect(page.getByRole("img", { name: "Ynot Trade AI" })).toBeVisible();
  await accessible(page);
  await signIn(page);
  await page.getByRole("link", { name: "Bots" }).click();
  await expect(page).toHaveTitle("Bots | Ynot Trade AI");
});

test("a provider outage is shown honestly", async ({ page }) => {
  await signIn(page);
  await page.route("**/api/market/*/quote", (r) => r.fulfill({ status: 503, json: { code: "PROVIDER_UNAVAILABLE", message: "Coinbase Exchange did not return usable data (HTTP 500). No price is shown in its place." } }));
  await page.reload();
  await expect(page.getByText(/No price is shown in its place/)).toBeVisible();
  await expect(page.locator(".price")).toHaveCount(0);
});
