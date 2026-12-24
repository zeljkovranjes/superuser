// A person in a browser against a running test backend: opens a page, signs in at the test Steam, presses the button.
//   node test/browse.ts <url> <steam id> [cookie file] [look]
// Prints the text of each page. With "look" it presses nothing.

import { existsSync, readFileSync, writeFileSync } from "node:fs";

const [url, steam, file = "", look = ""] = process.argv.slice(2);
const jar = new Map<string, string>(file && existsSync(file) ? (JSON.parse(readFileSync(file, "utf8")) as [string, string][]) : []);

async function go(to: string, init: RequestInit = {}): Promise<string> {
  for (let hops = 0; hops < 6; hops++) {
    const headers = { ...(init.headers as Record<string, string>), cookie: [...jar].map(([k, v]) => `${k}=${v}`).join("; "), "x-test-steam": steam };
    const response = await fetch(to, { ...init, headers, redirect: "manual" });
    for (const cookie of response.headers.getSetCookie()) {
      const pair = cookie.split(";")[0];
      jar.set(pair.slice(0, pair.indexOf("=")), pair.slice(pair.indexOf("=") + 1));
    }
    if (response.status < 300 || response.status > 399) {
      const html = await response.text();
      const words = html.replace(/<style>[\s\S]*?<\/style>/, "").replace(/<[^>]+>/g, " ").replace(/&#(\d+);/g, (_, c) => String.fromCharCode(c)).replace(/\s+/g, " ").trim();
      console.log(`${response.status} ${words}`);
      return html;
    }
    to = response.headers.get("location")!;
    init = {};
  }
  throw new Error("too many redirects");
}

const html = await go(url);
const action = /action="([^"]+)"/.exec(html)?.[1];
const csrf = /name="csrf" value="([^"]+)"/.exec(html)?.[1];
if (action && csrf && look !== "look")
  await go(action, { method: "POST", body: `csrf=${csrf}`, headers: { origin: new URL(url).origin, "content-type": "application/x-www-form-urlencoded" } });
if (file) writeFileSync(file, JSON.stringify([...jar]));
