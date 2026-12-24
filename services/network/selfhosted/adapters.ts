// The databases the self-hosted server can use, chosen with DATABASE. Add yours here (services/network/README.md).

import type { Store } from "../src/adapter.ts";

export const ADAPTERS: Record<string, (url: string) => Promise<Store>> = {
  sqlite: async (url) => (await import("./sqlite.ts")).openSqlite(url || "network.db"),
};
