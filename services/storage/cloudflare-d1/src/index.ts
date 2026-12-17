// Superuser remote storage, protocol version 1 (services/storage/README.md), on Cloudflare D1.
// GET {address}/v1/{request}?{parameters}&n={nonce}&t={time}&sig={signature}; every answer is a PNG picture.
// GET {address}/ is a short start page (src/page.ts).

import * as answers from "./answers";
import { type Answer, bad, refuse } from "./answers";
import { readBatch } from "./batch";
import { findKey } from "./key";
import { page } from "./page";
import { encode } from "./png";
import { verify } from "./sign";
import * as store from "./store";
import { decodeText, encodeText, isPath } from "./text";

export interface Bindings {
  DB: D1Database;
  /** The access key (a secret): 32 to 128 letters, digits and - . _ ~ + / = */
  ACCESS_KEY?: string;
  /** Optional: the path the service is served under on your own domain, e.g. "/storage". */
  PREFIX?: string;
}

const SERVICE = "Cloudflare D1";
const CLOCK_WINDOW_MS = 5 * 60 * 1000;
const PAGE_BYTES = 200_000;
const MOST_ANSWER_BYTES = 2_097_152;
const MOST_PIECES = 400;
const MOST_PIECE_CHARS = 6000;

// The parameters of each request, besides n and t.
const REQUESTS: Record<string, readonly string[]> = {
  "session/init": ["w"],
  "session/claim": ["w", "u", "mode"],
  "records/push": ["w", "u", "i", "c", "d"],
  "records/pull": ["w", "a"],
};
const ROUTE = /^(.*)\/v1\/(session\/init|session\/claim|records\/push|records\/pull)$/;
const VALUE = /^[A-Za-z0-9_-]*$/;
const HEX32 = /^[0-9a-fA-F]{32}$/;
const SIGNATURE = /^[0-9a-f]{64}$/;
const NUMBER = /^[0-9]{1,16}$/;

/** The parameters in `query` (no sig): exactly those of the request plus n and t, once each, in the allowed characters. */
function readParameters(query: string, names: readonly string[]): Map<string, string> | Answer {
  const params = new Map<string, string>();
  for (const part of query.split("&")) {
    const eq = part.indexOf("=");
    const name = eq < 0 ? part : part.slice(0, eq);
    const value = eq < 0 ? "" : part.slice(eq + 1);
    if (eq < 0 || (!names.includes(name) && name !== "n" && name !== "t")) return bad(`unknown parameter "${name}"`);
    if (params.has(name)) return bad(`the parameter "${name}" appears twice`);
    if (!VALUE.test(value)) return bad(`the parameter "${name}" has characters other than A-Z a-z 0-9 - _`);
    params.set(name, value);
  }
  for (const name of [...names, "n", "t"]) if (!params.has(name)) return bad(`the parameter "${name}" is missing`);
  if (!HEX32.test(params.get("n")!)) return bad("n is not 32 hex digits");
  if (!NUMBER.test(params.get("t")!)) return bad("t is not a time in milliseconds");
  return params;
}

/** The change number u, or the refusal: malformed, or ahead of the service's clock by more than the clock window. */
function readU(text: string): number | Answer {
  const u = Number(text);
  if (!NUMBER.test(text) || !Number.isSafeInteger(u) || u < 1) return bad("u is not a change number");
  return u > Date.now() + CLOCK_WINDOW_MS ? answers.FUTURE_CHANGE : u;
}

/** The answer when a change was refused by its transaction: another writer, or seq (or a newer upload) got there first. */
async function lostRace(db: D1Database, w: string): Promise<Answer> {
  const now = await store.readState(db);
  return now.writer !== w ? answers.otherWriter(now.writer) : answers.oldChange(now.seq);
}

async function init(db: D1Database): Promise<Answer> {
  const counts = await store.readCounts(db);
  return { ok: true, v: 1, service: SERVICE, ...counts, now: Date.now() };
}

async function claim(db: D1Database, w: string, params: Map<string, string>): Promise<Answer> {
  const u = readU(params.get("u")!);
  const mode = params.get("mode");
  if (typeof u !== "number") return u;
  if (mode !== "take" && mode !== "reset") return bad('mode is not "take" or "reset"');
  if (!(await store.claim(db, w, u, mode === "reset"))) return answers.oldChange((await store.readState(db)).seq);
  return init(db);
}

async function push(db: D1Database, w: string, params: Map<string, string>): Promise<Answer> {
  const u = readU(params.get("u")!);
  const i = Number(params.get("i"));
  const c = Number(params.get("c"));
  const d = params.get("d")!;
  if (typeof u !== "number") return u;
  if (!/^[0-9]{1,6}$/.test(params.get("c")!) || c < 1) return bad("c is not a number of pieces");
  if (c > MOST_PIECES) return refuse("size", "The upload has more than 400 pieces.");
  if (!/^[0-9]{1,3}$/.test(params.get("i")!) || i >= c) return bad("i is not a piece of this upload");
  if (d.length < 1 || d.length > MOST_PIECE_CHARS) return bad("d is not 1 to 6,000 characters");

  const state = await store.readState(db);
  if (state.writer !== w) return answers.otherWriter(state.writer);
  if (u <= state.seq) return answers.oldChange(state.seq);
  if (i < c - 1) return (await store.savePiece(db, w, u, i, d)) ? { ok: true, done: false } : lostRace(db, w);

  const earlier = await store.readPieces(db, u, c - 1);
  if (earlier === null) return answers.MISSING_PIECES;
  earlier.push(d);
  const batch = readBatch(earlier.join(""));
  if ("ok" in batch) return batch;
  return (await store.apply(db, w, u, batch)) ? { ok: true, done: true, seq: u } : lostRace(db, w);
}

async function pull(db: D1Database, params: Map<string, string>): Promise<Answer> {
  const a = params.get("a")!;
  const after = a === "" ? "" : decodeText(a);
  if (after === null || (a !== "" && !isPath(after))) return bad("a is not base64url of a path");
  const found = await store.readPage(db, after, PAGE_BYTES);
  const last = found.records[found.records.length - 1];
  const next = found.more ? encodeText(last[0]) : "";
  return { ok: true, complete: found.complete, seq: found.seq, records: found.records, next };
}

/** The answer to `request` (a known request name) whose full address is `address`. */
async function answer(request: string, address: string, env: Bindings): Promise<Answer> {
  const key = findKey(env);
  if (key === null) return answers.NO_KEY;
  const q = address.indexOf("?");
  const query = q < 0 ? "" : address.slice(q + 1);
  const cut = query.lastIndexOf("&sig=");
  if (cut < 0) return answers.NOT_SIGNED;
  const signature = query.slice(cut + 5);
  if (!SIGNATURE.test(signature) || !(await verify(key, `${request}?${query.slice(0, cut)}`, signature))) return answers.WRONG_KEY;

  const params = readParameters(query.slice(0, cut), REQUESTS[request]);
  if (!(params instanceof Map)) return params;
  if (Math.abs(Number(params.get("t")) - Date.now()) > CLOCK_WINDOW_MS) return answers.CLOCK;
  const w = params.get("w")!;
  if (!HEX32.test(w)) return bad("w is not 32 hex digits");

  try {
    if (request === "session/init") return await init(env.DB);
    if (request === "session/claim") return await claim(env.DB, w.toLowerCase(), params);
    if (request === "records/push") return await push(env.DB, w.toLowerCase(), params);
    return await pull(env.DB, params);
  } catch (error) {
    console.error(`${request} failed: ${error instanceof Error ? error.message : String(error)}`);
    return answers.BUSY;
  }
}

async function picture(value: Answer): Promise<Response> {
  let json = new TextEncoder().encode(JSON.stringify(value));
  if (json.length > MOST_ANSWER_BYTES)
    json = new TextEncoder().encode(JSON.stringify(refuse("size", "The answer would be larger than 2,097,152 bytes.")));
  return new Response(await encode(json), { headers: { "content-type": "image/png", "cache-control": "no-store" } });
}

export default {
  async fetch(request, env): Promise<Response> {
    const url = new URL(request.url);
    const route = ROUTE.exec(url.pathname);
    if (route && request.method === "GET") return picture(await answer(route[2], request.url, env));
    const prefix = (env.PREFIX ?? "").replace(/\/+$/, "");
    const home = url.pathname === "/" || (prefix !== "" && (url.pathname === prefix || url.pathname === `${prefix}/`));
    if (home && request.method === "GET") return page(url, env);
    return new Response("Not found.\n", { status: 404, headers: { "content-type": "text/plain; charset=utf-8" } });
  },
} satisfies ExportedHandler<Bindings>;
