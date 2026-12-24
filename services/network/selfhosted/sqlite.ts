// The adapter for a local SQLite file in WAL mode, with the SQLite that comes with Node.js.

import { readdirSync, readFileSync } from "node:fs";
import { DatabaseSync, type StatementSync } from "node:sqlite";
import { type Row, type Statement, SqlStore } from "../adapters/sql.ts";

const MIGRATIONS = new URL("../migrations/", import.meta.url);

export interface SqliteStore extends SqlStore {
  close(): void;
}

/** Opens (or creates) the database file and brings its tables up to date. */
export function openSqlite(path: string): SqliteStore {
  const db = new DatabaseSync(path);
  db.exec("PRAGMA journal_mode = WAL; PRAGMA synchronous = NORMAL; PRAGMA busy_timeout = 5000");
  migrate(db);
  const prepared = new Map<string, StatementSync>();
  const run = ([sql, ...values]: Statement) => {
    let statement = prepared.get(sql);
    if (!statement) {
      statement = db.prepare(sql);
      prepared.set(sql, statement);
    }
    // Numbered parameters: node:sqlite takes them in order
    return { statement, values };
  };
  const all = (statement: Statement): Row[] => {
    const { statement: query, values } = run(statement);
    return query.all(...values) as Row[];
  };
  const store = new SqlStore("SQLite", {
    all: async (statement) => all(statement),
    // No await between BEGIN and COMMIT: nothing else of this process gets in between
    batch: async (statements) => {
      db.exec("BEGIN IMMEDIATE");
      try {
        const results = statements.map((statement) => {
          if (/^\s*(SELECT|WITH)/.test(statement[0])) return { rows: all(statement), changes: 0 };
          const { statement: change, values } = run(statement);
          return { rows: [], changes: Number(change.run(...values).changes) };
        });
        db.exec("COMMIT");
        return results;
      } catch (error) {
        db.exec("ROLLBACK");
        throw error;
      }
    },
  });
  return Object.assign(store, { close: () => db.close() });
}

// The files D1 applies, in the same order, each once
function migrate(db: DatabaseSync): void {
  db.exec("CREATE TABLE IF NOT EXISTS migrations (name TEXT PRIMARY KEY NOT NULL)");
  const done = new Set(db.prepare("SELECT name FROM migrations").all().map((row) => row.name));
  for (const name of readdirSync(MIGRATIONS).filter((file) => file.endsWith(".sql")).sort()) {
    if (done.has(name)) continue;
    db.exec("BEGIN IMMEDIATE");
    try {
      db.exec(readFileSync(new URL(name, MIGRATIONS), "utf8"));
      db.prepare("INSERT INTO migrations (name) VALUES (?)").run(name);
      db.exec("COMMIT");
    } catch (error) {
      db.exec("ROLLBACK");
      throw error;
    }
  }
}
