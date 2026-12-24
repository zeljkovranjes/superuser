// The two ways in: signed GET requests answered as PNG pictures for game servers, and JSON for everything else. Both only
// read a request and call the API; nothing is decided here.

import { encode } from "../../storage/cloudflare-d1/src/png.ts";
import { decodeText } from "../../storage/cloudflare-d1/src/text.ts";
import type { Audit, Punishment, Staff } from "./adapter.ts";
import { bad, type Code, HTTP_STATUS, NOT_LINKED, Refusal, WRONG_SECRET } from "./answers.ts";
import { Api, type Batch, type Caller, type Options, readBatch, readBeat, readLooks, type SyncRequest } from "./api.ts";
import { packAudit, packPunishment, packStaff, unpackChange } from "./pack.ts";
import { displayCode, Pages, STEAM, type Steam } from "./steam.ts";
import { HEX32, HEX64, isSteamId, randomId, sameSecret, secretsProblem, verify } from "./token.ts";

type Json = Record<string, unknown>;

const CLOCK_MS = 5 * 60_000;
const MOST_PIECES = 64;
const MOST_PIECE_CHARS = 6000;
const MOST_ANSWER_BYTES = 2_097_152;
const MOST_BODY_BYTES = 512_000;
const VALUE = /^[A-Za-z0-9_-]*$/;
const TIME = /^\d{13}$/;

// The parameters of each request of the game route, besides n, t and sig
const REQUESTS: Record<string, readonly string[]> = {
  "pair/start": ["steam", "name", "address"],
  "pair/poll": ["w", "device"],
  sync: ["w", "s", "x", "h", "v", "b", "u", "i", "c", "d"],
  piece: ["w", "u", "i", "c", "d"],
  load: ["w", "a", "z"],
  history: ["w", "q"],
  owner: ["w", "d", "k", "p"],
  leave: ["w"],
  "remote/open": ["w", "to", "steam", "name"],
  "remote/queue": ["w", "u", "i", "c", "d"],
  "remote/cancel": ["w", "c"],
  "remote/end": ["w", "c", "steam"],
};

export interface NetworkOptions extends Options {
  /** The address people and servers reach the backend at, without a slash at the end. */
  base: (request: Request) => string;
  steam?: Steam;
}

/** The backend as one function from request to response. */
export function createNetwork(options: NetworkOptions): (request: Request) => Promise<Response> {
  const api = new Api(options);
  const pages = new Pages(api, options.steam ?? STEAM);
  const problem = secretsProblem(options.secrets);

  return async (request) => {
    const base = options.base(request);
    const url = new URL(request.url);
    const prefix = new URL(base).pathname.replace(/\/$/, "");
    if (!url.pathname.startsWith(`${prefix}/`)) return new Response("Not found.\n", { status: 404 });
    const path = url.pathname.slice(prefix.length);

    if (path.startsWith("/v1/")) {
      const name = path.slice(4);
      if (request.method !== "GET" || !Object.hasOwn(REQUESTS, name)) return new Response("Not found.\n", { status: 404 });
      return picture(await answer(async () => {
        if (problem) throw new Refusal("setup", problem);
        return pack(await game(api, name, request.url.slice(request.url.indexOf("?") + 1), base));
      }, name));
    }
    if (path === "/confirm" || path.startsWith("/steam/")) {
      if (problem) return new Response(`${problem}\n`, { status: 503 });
      return pages.handle(request, base, path, url.search);
    }
    if (path === "/") return new Response(`Superuser network backend. ${problem ?? "It is ready: enter this address in the Network menu in the game."}\n`, { headers: { "content-type": "text/plain; charset=utf-8" } });

    const result = await answer(async () => {
      if (problem) throw new Refusal("setup", problem);
      return json(api, request, path, url.searchParams, base);
    }, `${request.method} ${path}`);
    return Response.json(result, { status: result.ok ? 200 : HTTP_STATUS[result.code as Code], headers: { "cache-control": "no-store" } });
  };
}

async function answer(run: () => Promise<Json>, what: string): Promise<Json & { ok: boolean }> {
  try {
    return { ok: true, ...(await run()) };
  } catch (error) {
    if (error instanceof Refusal) return { ok: false, code: error.code, error: error.message };
    // The name of the request only: its address carries the changes
    console.error(`${what} failed: ${error instanceof Error ? error.message : String(error)}`);
    return { ok: false, code: "busy", error: "The network's database didn't answer. Superuser tries again by itself." };
  }
}

async function picture(value: Json): Promise<Response> {
  let bytes = new TextEncoder().encode(JSON.stringify(value));
  if (bytes.length > MOST_ANSWER_BYTES) bytes = new TextEncoder().encode(JSON.stringify({ ok: false, code: "limit", error: "The answer is too large." }));
  return new Response(await encode(bytes), { headers: { "content-type": "image/png", "cache-control": "no-store" } });
}

function pack(value: Json): Json {
  const packed = { ...value };
  if (value.punishments) packed.punishments = (value.punishments as Punishment[]).map(packPunishment);
  if (value.staff) packed.staff = (value.staff as Staff[]).map(packStaff);
  if (value.audit) packed.audit = (value.audit as Audit[]).map(packAudit);
  return packed;
}

function readTime(api: Api, value: string | undefined): number {
  if (!value || !TIME.test(value)) throw bad("t");
  const time = Number(value);
  if (Math.abs(time - api.now()) > CLOCK_MS) throw new Refusal("clock", "The game server's clock is more than five minutes off. Correct it and try again.");
  return time;
}

function readNumber(value: string | undefined, most: number, name: string): number {
  if (!value || !/^\d{1,16}$/.test(value) || Number(value) > most) throw bad(name);
  return Number(value);
}

function decode(value: string, name: string): string {
  const decoded = decodeText(value);
  if (decoded === null) throw bad(name);
  return decoded;
}

function decodeJson(value: string, name: string): unknown {
  try {
    return JSON.parse(decode(value, name));
  } catch {
    throw bad(name);
  }
}

// ---- The game route

async function game(api: Api, name: string, query: string, base: string): Promise<Json> {
  const cut = query.lastIndexOf("&sig=");
  const signature = cut < 0 ? "" : query.slice(cut + 5);
  if (!HEX64.test(signature)) throw bad("it isn't signed");
  const signed = query.slice(0, cut);
  const params = new Map<string, string>();
  for (const part of signed.split("&")) {
    const eq = part.indexOf("=");
    const key = part.slice(0, Math.max(0, eq));
    if (params.has(key) || (key !== "n" && key !== "t" && !REQUESTS[name].includes(key)) || !VALUE.test(part.slice(eq + 1))) throw bad(`the parameter "${key.slice(0, 20)}"`);
    params.set(key, part.slice(eq + 1));
  }
  const get = (key: string) => {
    const value = params.get(key);
    if (value === undefined) throw bad(`${key} is missing`);
    return value;
  };
  for (const key of REQUESTS[name]) get(key);
  const proves = (key: string) => verify(key, `${name}?${signed}`, signature);

  if (name === "pair/start") {
    if (!(await proves(api.secrets.pairingSecret))) throw new Refusal("auth", WRONG_SECRET);
    readTime(api, params.get("t"));
    const { device, server_id, token } = await api.pairStart(get("steam"), decode(get("name"), "name"), decode(get("address"), "address"));
    return { server_id, token, device, code: await displayCode(api, device), url: `${base}/steam/link?device=${device}` };
  }
  if (name === "pair/poll") {
    if (!HEX32.test(get("device"))) throw bad("device");
    const linked = await api.pairPoll(get("device"), get("w"), proves);
    return { linked };
  }

  const caller = await api.caller(get("w"));
  if (!caller || !(await proves(caller.token))) throw new Refusal("auth", NOT_LINKED);
  const sentAt = readTime(api, params.get("t"));
  await api.admit(caller);
  return operate(api, caller, name, get, sentAt, signed, base);
}

async function operate(api: Api, caller: Caller, name: string, get: (key: string) => string, sentAt: number, signed: string, base: string): Promise<Json> {
  const here = caller.server.server_id;
  /** The JSON of an upload whose last piece this is. */
  const joined = async (): Promise<unknown> => {
    const { upload, count, text } = readPiece(get, true);
    const earlier = await api.store.readPieces(here, upload, count - 1);
    if (earlier === null) throw new Refusal("pieces", "Part of the upload is missing. Send it again.");
    const value = decodeJson([...earlier, text].join(""), "the upload");
    if (count > 1) await api.store.dropPieces(here, upload);
    return value;
  };
  switch (name) {
    case "piece": {
      const { upload, index, count, text } = readPiece(get);
      if (index >= count - 1) throw bad("the last piece travels with sync");
      await api.store.savePiece(here, upload, index, text);
      return {};
    }
    case "sync": {
      let batch: Batch | null = null;
      if (get("c") !== "0") batch = readBatch(await joined());
      if (batch) batch.changes = batch.changes.map(unpackChange);
      return api.sync(caller, readSync(get, sentAt, batch));
    }
    case "load":
      return api.load(caller, readNumber(get("a"), Number.MAX_SAFE_INTEGER, "a"), readNumber(get("z"), Number.MAX_SAFE_INTEGER, "z"));
    case "history":
      return api.history(get("q"));
    case "owner": {
      const at = signed.indexOf("&p=");
      if (!HEX64.test(get("p")) || !HEX32.test(get("k")) || !(await verify(api.secrets.pairingSecret, `owner/owner?${signed.slice(0, at)}`, get("p")))) throw new Refusal("auth", WRONG_SECRET);
      return api.owner(caller, readObject(decodeJson(get("d"), "d")), get("k"));
    }
    case "leave":
      return api.leave(caller);
    case "remote/open": {
      const { device } = await api.openSession(caller, get("to"), get("steam"), decode(get("name"), "name"));
      return { code: await displayCode(api, device), url: `${base}/steam/link?device=${device}` };
    }
    case "remote/queue":
      return withPage(await api.queue(caller, readObject(await joined())), base);
    case "remote/cancel":
      return api.cancel(caller, get("c"));
    default:
      return api.endSession(caller, get("c"), get("steam"));
  }
}

const withPage = (answer: Json, base: string): Json => (answer.confirm ? { ...answer, url: `${base}/confirm?c=${(answer.command as { id: string }).id}` } : answer);

function readObject(value: unknown): Json {
  if (typeof value !== "object" || value === null || Array.isArray(value)) throw bad("it isn't an object");
  return value as Json;
}

function readPiece(get: (key: string) => string, last = false) {
  const upload = readNumber(get("u"), Number.MAX_SAFE_INTEGER, "u");
  const count = readNumber(get("c"), MOST_PIECES, "c");
  const index = readNumber(get("i"), MOST_PIECES, "i");
  const text = get("d");
  if (count < 1 || (last && index !== count - 1) || text.length < 1 || text.length > MOST_PIECE_CHARS) throw bad("a piece of the upload");
  return { upload, count, index, text };
}

function readSync(get: (key: string) => string, sentAt: number, batch: Batch | null): SyncRequest {
  const view = get("v") === "-" ? { list: "", looks: [] } : readObject(decodeJson(get("v"), "v"));
  return {
    cursor: readNumber(get("s"), Number.MAX_SAFE_INTEGER, "s"),
    inbox: get("x") === "-1" ? -1 : readNumber(get("x"), Number.MAX_SAFE_INTEGER, "x"),
    hold: readNumber(get("h"), 60_000, "h"),
    list: isSteamId(view.list) ? view.list : "",
    looks: readLooks(view.looks ?? []),
    beat: readBeat(decodeJson(get("b"), "b"), sentAt),
    batch,
  };
}

// ---- The JSON route

async function json(api: Api, request: Request, path: string, search: URLSearchParams, base: string): Promise<Json> {
  const method = request.method;
  const parts = path.slice(1).split("/").map(decodeURIComponent);
  const body = method === "GET" ? {} : await readBody(request);
  const string = (key: string) => (typeof body[key] === "string" ? (body[key] as string) : "");
  const is = (verb: string, ...shape: string[]) => method === verb && parts.length === shape.length && shape.every((part, i) => part === ":" || part === parts[i]);
  const bearer = /^Bearer (([0-9a-f]{32})\.[0-9a-f]{64})$/.exec(request.headers.get("authorization") ?? "");
  const now = api.now();

  if (is("POST", "pair")) {
    if (!(await sameSecret(string("pairing_secret"), api.secrets.pairingSecret))) throw new Refusal("auth", WRONG_SECRET);
    const { device, server_id, token } = await api.pairStart(string("owner_steam_id"), string("name"), string("address"));
    return { server_id, server_token: token, device, code: await displayCode(api, device), url: `${base}/steam/link?device=${device}`, linked: false };
  }
  if (!bearer) throw new Refusal("auth", NOT_LINKED);
  const [, given, serverId] = bearer;
  const isToken = async (token: string) => sameSecret(given, token);
  if (is("GET", "pair")) {
    const device = search.get("device") ?? "";
    if (!HEX32.test(device)) throw bad("device");
    return { linked: await api.pairPoll(device, serverId, isToken) };
  }
  const caller = await api.caller(serverId);
  if (!caller || !(await isToken(caller.token))) throw new Refusal("auth", NOT_LINKED);
  await api.admit(caller);

  /** One change as a batch of one: the same path a game server's outbox takes. */
  const change = async (entry: Json): Promise<Json> => {
    const answer = await api.sync(caller, { cursor: caller.seq, inbox: null, hold: 0, list: "", looks: [], beat: null, batch: readBatch({ changes: [entry] }) });
    const [refused] = answer.refused as [string, never, string][];
    if (refused) throw new Refusal(refused[1], refused[2]);
    return { id: entry.id };
  };
  const owner = async (what: Json): Promise<Json> => {
    if (!(await sameSecret(string("pairing_secret"), api.secrets.pairingSecret))) throw new Refusal("auth", WRONG_SECRET);
    return api.owner(caller, what, randomId());
  };
  const query = (key: string, most: number) => (search.has(key) ? readNumber(search.get(key)!, most, key) : 0);

  if (is("GET", "sync")) {
    const live = caller.server;
    const beat = search.has("players") ? { live: { ...live, player_count: query("players", 1024) }, remote_enabled: live.remote_enabled, sent_at: now } : null;
    if (beat) {
      const { player_count, max_players, current_map, started_at, tickrate, avg_frame_ms } = beat.live;
      beat.live = { player_count, max_players, current_map, started_at, tickrate, avg_frame_ms } as typeof beat.live;
    }
    return api.sync(caller, { cursor: query("since", Number.MAX_SAFE_INTEGER), inbox: search.has("inbox") ? query("inbox", Number.MAX_SAFE_INTEGER) : null, hold: query("wait", 60_000), list: "", looks: [], beat, batch: null });
  }
  // Everything the game route's sync can do
  if (is("POST", "sync")) {
    const n = (key: string, otherwise: number) => (typeof body[key] === "number" && Number.isSafeInteger(body[key]) ? (body[key] as number) : otherwise);
    return api.sync(caller, {
      cursor: n("since", 0),
      inbox: n("inbox", -1),
      hold: n("wait", 0),
      list: isSteamId(body.list) ? body.list : "",
      looks: readLooks(body.looks ?? []),
      beat: body.beat === undefined ? null : readBeat(body.beat, now),
      batch: body.batch === undefined ? null : readBatch(body.batch),
    });
  }
  if (is("GET", "load")) return api.load(caller, query("from", Number.MAX_SAFE_INTEGER), query("to", Number.MAX_SAFE_INTEGER));
  if (is("GET", "servers")) return api.serverList(caller);
  if (is("GET", "history", ":")) return api.history(parts[1]);
  if (is("POST", "punishments")) return change({ created: now, ...body, op: "punish" });
  if (is("POST", "punishments", ":", "revoke"))
    return body.pairing_secret === undefined ? change({ ...body, op: "revoke", punishment: parts[1] }) : owner({ do: "revoke_punishment", punishment: parts[1], reason: body.reason });
  if (is("POST", "staff")) return change({ scope: "global", ...body, op: "staff" });
  if (is("DELETE", "staff", ":")) return change({ actor: "console", id: randomId(), ...body, op: "staff", steam: parts[1], rank: "", scope: "global" });
  if (is("POST", "servers", ":", "revoke")) return owner({ do: "revoke_server", server: parts[1], window: body.window ?? "none" });
  if (is("PATCH", "config")) return owner({ ...body, do: "config" });
  if (is("POST", "remote-sessions")) {
    const { device } = await api.openSession(caller, string("target_server_id"), string("steam_id"), string("actor_name"));
    return { code: await displayCode(api, device), url: `${base}/steam/link?device=${device}` };
  }
  if (is("DELETE", "remote-sessions", ":")) return api.endSession(caller, parts[1], "");
  if (is("POST", "remote-commands")) return withPage(await api.queue(caller, { id: body.id, session: body.session_id, action: body.action, payload: body.payload, target: body.target_server_id, steam: body.steam_id, name: body.actor_name }), base);
  if (is("DELETE", "remote-commands", ":")) return api.cancel(caller, parts[1]);
  if (is("POST", "remote-commands", ":", "ack")) {
    const batch = readBatch({ acks: [[parts[1], body.status, body.message ?? ""]] });
    await api.sync(caller, { cursor: caller.seq, inbox: null, hold: 0, list: "", looks: [], beat: null, batch });
    return {};
  }
  throw new Refusal("missing", "There is no such request.");
}

async function readBody(request: Request): Promise<Json> {
  const text = await request.text();
  if (text.length > MOST_BODY_BYTES) throw bad("the body is too large");
  if (text === "") return {};
  try {
    return readObject(JSON.parse(text));
  } catch {
    throw bad("the body isn't a JSON object");
  }
}
