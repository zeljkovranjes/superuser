// The suite on every built-in adapter: D1 (the real one, in the local Workers runtime), SQLite and memory. With ADAPTER set
// to a module that exports open(), on that one instead.

import { mkdtempSync, readdirSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join, resolve } from "node:path";
import { after } from "node:test";
import { pathToFileURL } from "node:url";
import { getPlatformProxy } from "wrangler";
import type { Store } from "../src/adapter.ts";
import { openD1 } from "../cloudflare/src/d1.ts";
import { openSqlite } from "../selfhosted/sqlite.ts";
import { open as openMemory } from "./memory.ts";
import { suite } from "./suite.ts";

if (process.env.ADAPTER) {
  const { open } = (await import(pathToFileURL(resolve(process.env.ADAPTER)).href)) as { open: () => Promise<Store> };
  suite(process.env.ADAPTER, open);
} else {
  suite("Memory", openMemory);
  suite("SQLite", async () => openSqlite(":memory:"));

  // One empty database per test, in the Workers runtime that wrangler brings
  const databases = Array.from({ length: 64 }, (_, i) => ({ binding: `DB${i}`, database_name: `db${i}`, database_id: `db${i}` }));
  const folder = mkdtempSync(join(tmpdir(), "superuser-network-"));
  writeFileSync(join(folder, "wrangler.json"), JSON.stringify({ name: "test", compatibility_date: "2026-12-10", d1_databases: databases }));
  const { env, dispose } = await getPlatformProxy<Record<string, Parameters<typeof openD1>[0]>>({ configPath: join(folder, "wrangler.json"), persist: false });
  const migrations = new URL("../migrations/", import.meta.url);
  const statements = readdirSync(migrations)
    .sort()
    .flatMap((file) => readFileSync(new URL(file, migrations), "utf8").replace(/--.*$/gm, "").split(";"))
    .filter((sql) => sql.trim() !== "");
  let next = 0;
  suite("D1", async () => {
    const db = env[`DB${next++}`];
    await db.batch(statements.map((sql) => db.prepare(sql)));
    return openD1(db);
  });
  after(async () => {
    await dispose();
    rmSync(folder, { recursive: true });
  });
}
