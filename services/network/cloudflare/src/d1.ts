// The adapter for Cloudflare D1. A D1 batch is one transaction.

import { type Row, type Statement, SqlStore } from "../../adapters/sql.ts";

/** What this uses of a D1 binding. */
interface D1 {
  prepare(sql: string): D1Statement;
  batch(statements: D1Statement[]): Promise<{ results: unknown[]; meta: { changes: number } }[]>;
}
interface D1Statement {
  bind(...values: unknown[]): D1Statement;
  all(): Promise<{ results: unknown[] }>;
}

export function openD1(db: D1): SqlStore {
  const prepare = ([sql, ...values]: Statement) => db.prepare(sql).bind(...values);
  return new SqlStore("Cloudflare D1", {
    all: async (statement) => (await prepare(statement).all()).results as Row[],
    batch: async (statements) => (await db.batch(statements.map(prepare))).map(({ results, meta }) => ({ rows: results as Row[], changes: meta.changes })),
  });
}
