// The D1 side. Every change (a claim, a stored piece, an applied batch) runs as one db.batch, which is one
// transaction, and every statement in it repeats the checks the change depends on (the writer, seq, and for pieces and
// batches that no newer upload has pieces stored). The change count of the statement that sets seq (or stores the
// piece) says whether the change happened, so two requests racing each other can never both apply, whatever they read
// before.

import type { Batch, Put } from "./batch";

export interface State {
  writer: string;
  seq: number;
  complete: boolean;
}

export interface Counts extends State {
  records: number;
  bytes: number;
}

const META = `(SELECT v FROM meta WHERE k = 'writer') AS writer, (SELECT v FROM meta WHERE k = 'seq') AS seq,
  (SELECT v FROM meta WHERE k = 'complete') AS complete`;

// ?1 is the writer, ?2 the change number u.
const CLAIM_GUARD = `(SELECT v FROM meta WHERE k = 'seq') < ?2`;
const WRITE_GUARD = `(SELECT v FROM meta WHERE k = 'writer') = ?1 AND ${CLAIM_GUARD}
  AND NOT EXISTS (SELECT 1 FROM pieces WHERE u > ?2)`;
const SET_SEQ = `UPDATE meta SET v = CAST(?2 AS INTEGER) WHERE k = 'seq' AND`;
const UPSERT = `ON CONFLICT (path) DO UPDATE SET size = excluded.size, wire = excluded.wire, updated = excluded.updated,
  body = excluded.body`;

// D1 refuses a bound value over 2,000,000 bytes: puts travel as JSON lists of at most this many bytes, and a record whose
// own entry is larger goes alone.
const MOST_LIST_BYTES = 900_000;

type Row = { writer: unknown; seq: unknown; complete: unknown };

function state(row: Row | null): State {
  return { writer: String(row?.writer ?? ""), seq: Number(row?.seq ?? 0), complete: Number(row?.complete ?? 1) !== 0 };
}

/** writer, seq and complete. */
export async function readState(db: D1Database): Promise<State> {
  return state(await db.prepare(`SELECT ${META}`).first<Row>());
}

/** writer, seq, complete, and the number of records and bytes of their bodies. */
export async function readCounts(db: D1Database): Promise<Counts> {
  const row = await db
    .prepare(`SELECT ${META}, records, bytes FROM (SELECT COUNT(*) AS records, COALESCE(SUM(size), 0) AS bytes FROM records)`)
    .first<Row & { records: number; bytes: number }>();
  return { ...state(row), records: Number(row?.records ?? 0), bytes: Number(row?.bytes ?? 0) };
}

/** Makes `writer` the writer (and with `reset`, deletes everything) if `u` is newer than seq. False when it isn't. */
export async function claim(db: D1Database, writer: string, u: number, reset: boolean): Promise<boolean> {
  const run = (sql: string) => db.prepare(sql).bind(writer, u);
  const statements = [run(`DELETE FROM pieces WHERE ${CLAIM_GUARD}`)];
  if (reset) {
    statements.push(run(`DELETE FROM records WHERE ${CLAIM_GUARD}`));
    statements.push(run(`UPDATE meta SET v = 0 WHERE k = 'complete' AND ${CLAIM_GUARD}`));
  }
  statements.push(run(`UPDATE meta SET v = ?1 WHERE k = 'writer' AND ${CLAIM_GUARD}`));
  statements.push(run(`${SET_SEQ} ${CLAIM_GUARD}`));
  const results = await db.batch(statements);
  return results[results.length - 1].meta.changes === 1;
}

/**
 * Keeps piece `i` of batch `u` from `writer` and drops pieces of older batches. False, with nothing changed, when
 * `writer` isn't the writer, `u` isn't newer than seq, or a newer upload already has pieces stored.
 */
export async function savePiece(db: D1Database, writer: string, u: number, i: number, d: string): Promise<boolean> {
  const results = await db.batch([
    db.prepare(`DELETE FROM pieces WHERE u < ?2 AND ${WRITE_GUARD}`).bind(writer, u),
    db.prepare(`INSERT OR REPLACE INTO pieces (u, i, d) SELECT ?2, ?3, ?4 WHERE ${WRITE_GUARD}`).bind(writer, u, i, d),
  ]);
  return results[1].meta.changes === 1;
}

/** Pieces 0 to `count - 1` of batch `u` in order, or null when one is missing. */
export async function readPieces(db: D1Database, u: number, count: number): Promise<string[] | null> {
  if (count === 0) return [];
  const { results } = await db.prepare(`SELECT d FROM pieces WHERE u = ?1 AND i < ?2 ORDER BY i`).bind(u, count).all<{ d: string }>();
  return results.length === count ? results.map((row) => row.d) : null;
}

/** The put lists: entries [path, body, size, wire] joined into JSON lists, and the puts too large for a list. */
function putLists(put: Put[]): { lists: string[]; alone: Put[] } {
  const lists: string[] = [];
  const alone: Put[] = [];
  let list: string[] = [];
  let bytes = 0;
  for (const item of put) {
    if (item.wire > MOST_LIST_BYTES) {
      alone.push(item);
      continue;
    }
    if (bytes + item.wire + 40 > MOST_LIST_BYTES) {
      lists.push(`[${list.join(",")}]`);
      list = [];
      bytes = 0;
    }
    list.push(`${item.entry.slice(0, -1)},${item.size},${item.wire}]`);
    bytes += item.wire + 40;
  }
  if (list.length > 0) lists.push(`[${list.join(",")}]`);
  return { lists, alone };
}

/**
 * Applies `batch` as change `u` of `writer` in one transaction. False, with nothing changed, when `writer` isn't the
 * writer, `u` isn't newer than seq, or a newer upload already has pieces stored.
 */
export async function apply(db: D1Database, writer: string, u: number, batch: Batch): Promise<boolean> {
  const now = Date.now();
  const statements: D1PreparedStatement[] = [];
  if (batch.del.length > 0) {
    const sql = `DELETE FROM records WHERE path IN (SELECT value FROM json_each(?3)) AND ${WRITE_GUARD}`;
    statements.push(db.prepare(sql).bind(writer, u, JSON.stringify(batch.del)));
  }
  const { lists, alone } = putLists(batch.put);
  for (const list of lists) {
    const sql = `INSERT INTO records (path, size, wire, updated, body)
      SELECT value ->> 0, value ->> 2, value ->> 3, ?4, value ->> 1 FROM json_each(?3)
      WHERE ${WRITE_GUARD} ${UPSERT}`;
    statements.push(db.prepare(sql).bind(writer, u, list, now));
  }
  for (const item of alone) {
    const sql = `INSERT INTO records (path, size, wire, updated, body) SELECT ?3, ?4, ?5, ?6, ?7 WHERE ${WRITE_GUARD} ${UPSERT}`;
    statements.push(db.prepare(sql).bind(writer, u, item.path, item.size, item.wire, now, item.body));
  }
  if (batch.complete) statements.push(db.prepare(`UPDATE meta SET v = 1 WHERE k = 'complete' AND ${WRITE_GUARD}`).bind(writer, u));
  const setSeq = statements.push(db.prepare(`${SET_SEQ} ${WRITE_GUARD}`).bind(writer, u)) - 1;
  // Last, once seq is u: drop the pieces only if this batch was applied
  const applied = `(SELECT v FROM meta WHERE k = 'seq') = ?2 AND (SELECT v FROM meta WHERE k = 'writer') = ?1`;
  statements.push(db.prepare(`DELETE FROM pieces WHERE ${applied}`).bind(writer, u));
  const results = await db.batch(statements);
  return results[setSeq].meta.changes === 1;
}

export interface Page {
  complete: boolean;
  seq: number;
  records: [string, string][];
  more: boolean;
}

/**
 * A page of records after `after` in path order, in one statement (one snapshot): records while the running total of
 * their `wire` bytes stays within `budget`, at least one, at most 1000. Bodies outside the page are never read.
 */
export async function readPage(db: D1Database, after: string, budget: number): Promise<Page> {
  const most = 1000;
  const sql = `WITH next AS (
      SELECT path, wire FROM records WHERE path > ?1 ORDER BY path LIMIT ${most + 1}
    ), ranked AS (
      SELECT path, SUM(wire) OVER (ORDER BY path ROWS UNBOUNDED PRECEDING) AS run,
        ROW_NUMBER() OVER (ORDER BY path) AS n, COUNT(*) OVER () AS total
      FROM next
    ), page AS (
      SELECT records.path AS path, records.body AS body, ranked.total AS total
      FROM ranked JOIN records ON records.path = ranked.path
      WHERE ranked.n <= ${most} AND (ranked.run <= ?2 OR ranked.n = 1)
    )
    SELECT ${META}, page.path AS path, page.body AS body, page.total AS total
    FROM (SELECT 1) LEFT JOIN page ON 1 ORDER BY page.path`;
  const { results } = await db
    .prepare(sql)
    .bind(after, budget)
    .all<Row & { path: string | null; body: string | null; total: number | null }>();
  const { complete, seq } = state(results[0] ?? null);
  const records: [string, string][] = [];
  for (const row of results) if (row.path !== null) records.push([row.path, row.body ?? ""]);
  return { complete, seq, records, more: records.length < Number(results[0]?.total ?? 0) };
}
