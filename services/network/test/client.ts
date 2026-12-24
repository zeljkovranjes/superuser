// A game server, a tool and a browser as the backend meets them, on a clock and a Steam the test controls.

import { createHash, createHmac, randomBytes, randomUUID } from "node:crypto";
import { inflateSync } from "node:zlib";
import type { Store } from "../src/adapter.ts";
import { createNetwork } from "../src/route.ts";
import type { Steam } from "../src/steam.ts";

export const OWNER = "76561198000000001";
/** Without TOKEN_SECRET, as most people set it up. */
export const SECRETS = { ownerSteamId: OWNER, pairingSecret: "pairing-secret-for-tests", tokenSecret: "" };
export const BASE = "https://network.test";
const STEAM_PAGE = "https://steam.test/openid/login";
const START = Date.parse("2026-12-23T12:00:00Z");

export type Json = Record<string, any>;
export const b64 = (value: unknown) => Buffer.from(typeof value === "string" ? value : JSON.stringify(value), "utf8").toString("base64url");
export const hmac = (key: string, text: string) => createHmac("sha256", Buffer.from(key, "utf8")).update(text).digest("hex");
export const hex = () => randomBytes(16).toString("hex");
export const sha256 = (text: string) => createHash("sha256").update(text).digest("hex");

/** The JSON in an answer picture (services/storage/README.md). The backend writes every row with filter 0. */
export function unpicture(png: Buffer): Json {
  const data: Buffer[] = [];
  let width = 0;
  for (let at = 8; at < png.length; ) {
    const size = png.readUInt32BE(at);
    const type = png.toString("latin1", at + 4, at + 8);
    if (type === "IHDR") width = png.readUInt32BE(at + 8);
    if (type === "IDAT") data.push(png.subarray(at + 8, at + 8 + size));
    at += 12 + size;
  }
  if (width !== 256) throw new Error("the picture isn't 256 wide");
  const raw = inflateSync(Buffer.concat(data));
  const row = 1 + width * 4;
  const bytes = Buffer.alloc((raw.length / row) * width * 3);
  let to = 0;
  for (let at = 0; at < raw.length; at += row) {
    if (raw[at] !== 0) throw new Error("a filtered row");
    for (let x = 0; x < width; x++) {
      const from = at + 1 + x * 4;
      if (raw[from + 3] !== 255) throw new Error("alpha isn't 255");
      to += raw.copy(bytes, to, from, from + 3);
    }
  }
  return JSON.parse(bytes.toString("utf8", 4, 4 + bytes.readUInt32BE(0)));
}

const PUNISHMENT = "seq id type target_steam_id target_name reason expires_at actor_steam_id actor_name origin_server_id target_server_id points revoked revoked_by revoke_reason created_at updated_at".split(" ");
const STAFF = "seq steam_id name rank_id scope servers origin_server_id updated_by updated_at".split(" ");
const AUDIT = "seq id action actor_steam_id actor_name origin_server_id target_steam_id summary created_at".split(" ");
const named = (names: string[], rows: unknown[][] | undefined) => rows?.map((row) => Object.fromEntries(names.map((name, i) => [name, row[i]])));

/** A refusal, thrown so that tests can name the code. */
export class Refused extends Error {
  readonly code: string;
  constructor(code: string, message: string) {
    super(message);
    this.code = code;
  }
}

export class World {
  now = START;
  steamDown = false;
  /** Runs while a held request waits. */
  onSleep: (() => Promise<void>) | null = null;
  slept = 0;
  readonly store: Store;
  readonly fetch: (request: Request) => Promise<Response>;
  #issued = new Set<string>();

  constructor(store: Store, mode: "cf_free" | "self_hosted" = "cf_free", secrets = SECRETS) {
    this.store = store;
    const steam: Steam = {
      endpoint: STEAM_PAGE,
      check: async (answer) => {
        if (this.steamDown) throw new Error("no answer");
        return answer.get("openid.mode") === "check_authentication" && this.#issued.delete(answer.get("openid.sig")!);
      },
    };
    this.fetch = createNetwork({
      store,
      secrets,
      mode,
      steam,
      base: () => BASE,
      now: () => this.now,
      sleep: async (ms) => {
        this.now += ms;
        this.slept += ms;
        const then = this.onSleep;
        this.onSleep = null;
        await then?.();
      },
    });
  }

  /** What Steam's page sends the browser back to once `steam` signed in there. */
  signedIn(location: string, steam: string, forged = false): string {
    const asked = new URL(location).searchParams;
    const back = new URL(asked.get("openid.return_to")!);
    const identity = `https://steamcommunity.com/openid/id/${steam}`;
    const sig = randomBytes(20).toString("base64url");
    if (!forged) this.#issued.add(sig);
    const answer = {
      ns: asked.get("openid.ns")!,
      mode: "id_res",
      op_endpoint: STEAM_PAGE,
      claimed_id: identity,
      identity,
      return_to: asked.get("openid.return_to")!,
      response_nonce: `${new Date(this.now).toISOString().slice(0, 19)}Z${randomBytes(6).toString("hex")}`,
      assoc_handle: "1234567890",
      signed: "signed,op_endpoint,claimed_id,identity,return_to,response_nonce,assoc_handle",
      sig,
    };
    for (const [key, value] of Object.entries(answer)) back.searchParams.set(`openid.${key}`, value);
    return back.href;
  }
}

/** A browser with cookies. */
export class Browser {
  #jar = new Map<string, string>();
  html = "";
  status = 0;

  readonly world: World;
  readonly steam: string;

  constructor(world: World, steam: string) {
    this.world = world;
    this.steam = steam;
  }

  async #send(url: string, init: RequestInit = {}): Promise<Response> {
    const headers = new Headers(init.headers);
    headers.set("cookie", [...this.#jar].map(([k, v]) => `${k}=${v}`).join("; "));
    const response = await this.world.fetch(new Request(url, { ...init, headers, redirect: "manual" }));
    for (const cookie of response.headers.getSetCookie()) {
      if (!/HttpOnly/.test(cookie) || !/SameSite=Lax/.test(cookie)) throw new Error(`a weak cookie: ${cookie}`);
      const [pair] = cookie.split(";");
      this.#jar.set(pair.slice(0, pair.indexOf("=")), pair.slice(pair.indexOf("=") + 1));
    }
    this.status = response.status;
    return response;
  }

  /** Opens a page and signs in at Steam when it asks to. */
  async open(url: string, forged = false): Promise<string> {
    let response = await this.#send(url);
    for (let hops = 0; response.status === 303 && hops < 4; hops++) {
      const to = response.headers.get("location")!;
      response = await this.#send(to.startsWith(STEAM_PAGE) ? this.world.signedIn(to, this.steam, forged) : to);
    }
    this.html = await response.text();
    return this.html;
  }

  /** Presses the page's button. */
  async press(origin = BASE, forged = false): Promise<string> {
    const action = /action="([^"]+)"/.exec(this.html)?.[1].replaceAll("&#38;", "&") ?? "";
    const csrf = /name="csrf" value="([^"]+)"/.exec(this.html)?.[1] ?? "";
    let response = await this.#send(action, { method: "POST", body: `csrf=${csrf}`, headers: { origin, "content-type": "application/x-www-form-urlencoded" } });
    for (let hops = 0; response.status === 303 && hops < 4; hops++) {
      const to = response.headers.get("location")!;
      response = await this.#send(to.startsWith(STEAM_PAGE) ? this.world.signedIn(to, this.steam, forged) : to);
    }
    this.html = await response.text();
    return this.html;
  }
}

export interface SyncOptions {
  since?: number;
  inbox?: number | null;
  players?: number;
  hold?: number;
  list?: string;
  looks?: [view: string, target: string, steam: string, got: number, sections: string][];
  asks?: [string, string][];
  shows?: [string, string][];
  heard?: [string, number][];
  closed?: string[];
  changes?: Json[];
  acks?: [string, string, string][];
  profile?: Json;
  details?: Json;
}

/** A linked server, over the game route or the JSON route. */
export abstract class Linked {
  id = "";
  token = "";
  started = START - 60_000;
  remote = true;
  map = "facepunch.flatgrass";
  readonly world: World;
  constructor(world: World) {
    this.world = world;
  }
  abstract readonly route: string;
  abstract startPair(name: string, steam?: string, secret?: string): Promise<Json>;
  abstract paired(device: string): Promise<boolean>;
  abstract sync(options?: SyncOptions): Promise<Json>;
  abstract change(change: Json): Promise<void>;
  abstract load(from?: number, to?: number): Promise<Json>;
  abstract history(steam: string): Promise<Json>;
  /** Asks for something only the network owner does. Answers the page's address. */
  abstract ask(action: string, payload: Json, steam?: string): Promise<Json>;
  abstract openSession(target: string, steam: string): Promise<Json>;
  abstract queue(command: Json): Promise<Json>;
  abstract ack(id: string, status: string, message?: string): Promise<void>;
  abstract cancel(id: string): Promise<void>;
  abstract endSession(id: string): Promise<void>;

  async link(name: string): Promise<this> {
    const start = await this.startPair(name);
    this.id = start.server_id;
    this.token = start.token;
    const browser = new Browser(this.world, OWNER);
    await browser.open(start.url);
    await browser.press();
    if (!/is linked/.test(browser.html)) throw new Error(`not linked: ${browser.html}`);
    return this;
  }
  /** Asks for it and has the network owner confirm it. Answers the command as it ended. */
  async owner(action: string, payload: Json): Promise<Json> {
    const { url, command } = await this.ask(action, payload);
    const browser = new Browser(this.world, OWNER);
    await browser.open(url);
    if (!/Confirmed/.test(await browser.press())) throw new Error(`not confirmed: ${browser.html}`);
    return (await this.world.store.command(command.id))!;
  }
  /** Opens a remote session with the Steam sign-in and answers its id. */
  async session(target: Linked, steam = OWNER, browser = new Browser(this.world, steam)): Promise<string> {
    const { url } = await this.openSession(target.id, steam);
    await browser.open(url);
    await browser.press();
    const [session] = (await this.world.store.sessions(this.world.now)).filter((s) => s.origin_server_id === this.id && s.target_server_id === target.id && s.steam_id === steam);
    if (!session) throw new Error(`no session: ${browser.html}`);
    return session.session_id;
  }
}

export class GameServer extends Linked {
  readonly route: string = "game route";

  async get(request: string, params: [string, string | number][], key = this.token, time = this.world.now): Promise<Json> {
    const query = [...params, ["n", hex()], ["t", time]].map(([k, v]) => `${k}=${v}`).join("&");
    return this.raw(`${request}?${query}&sig=${hmac(key, `${request}?${query}`)}`);
  }
  async raw(address: string): Promise<Json> {
    const response = await this.world.fetch(new Request(`${BASE}/v1/${address}`));
    if (response.status !== 200 || response.headers.get("content-type") !== "image/png" || response.headers.get("cache-control") !== "no-store") throw new Error(`${address.split("?")[0]}: ${response.status}`);
    const answer = unpicture(Buffer.from(await response.arrayBuffer()));
    if (!answer.ok) throw new Refused(answer.code, answer.error);
    if (answer.punishments) answer.punishments = named(PUNISHMENT, answer.punishments)!.map((p) => ({ ...p, revoked: p.revoked === 1, target_server_id: p.target_server_id || null }));
    if (answer.staff) answer.staff = named(STAFF, answer.staff);
    if (answer.audit) answer.audit = named(AUDIT, answer.audit);
    return answer;
  }
  startPair(name: string, steam = OWNER, secret = SECRETS.pairingSecret) {
    return this.get("pair/start", [["steam", steam], ["name", b64(name)], ["address", b64("")]], secret);
  }
  async paired(device: string) {
    return (await this.get("pair/poll", [["w", this.id], ["device", device]])).linked;
  }
  /** The parameters of a sync, for tests that send one twice or change it. */
  async syncParams({ since = 0, inbox = -1, players = 4, hold = 0, list = "", looks = [], ...batch }: SyncOptions = {}): Promise<[string, string | number][]> {
    const beat = [players, 32, this.started, this.remote ? 1 : 0, 50, 4.5, this.map];
    const params: [string, string | number][] = [["w", this.id], ["s", since], ["x", inbox ?? -1], ["h", hold], ["v", list || looks.length ? b64({ list, looks }) : "-"], ["b", b64(beat)]];
    if (batch.changes) batch.changes = batch.changes.map(packed);
    if (Object.keys(batch).length === 0) return [...params, ["u", 0], ["i", 0], ["c", 0], ["d", ""]];
    return [...params, ...(await this.upload(batch))];
  }
  /** Sends every piece of a value but the last, and answers the parameters of that one. */
  async upload(value: unknown): Promise<[string, string | number][]> {
    const pieces = b64(value).match(/.{1,6000}/g)!;
    const upload = ++this.world.now;
    for (let i = 0; i < pieces.length - 1; i++) await this.get("piece", [["w", this.id], ["u", upload], ["i", i], ["c", pieces.length], ["d", pieces[i]]]);
    return [["u", upload], ["i", pieces.length - 1], ["c", pieces.length], ["d", pieces.at(-1)!]];
  }
  async sync(options: SyncOptions = {}) {
    return this.get("sync", await this.syncParams(options));
  }
  async change(change: Json) {
    const { refused } = await this.sync({ changes: [change] });
    if (refused.length) throw new Refused(refused[0][1], refused[0][2]);
  }
  load(from = 0, to = 0) {
    return this.get("load", [["w", this.id], ["a", from], ["z", to]]);
  }
  history(steam: string) {
    return this.get("history", [["w", this.id], ["q", steam]]);
  }
  ask(action: string, payload: Json, steam = OWNER) {
    return this.queue({ id: randomUUID(), action, payload, steam, name: "Owner" });
  }
  openSession(target: string, steam: string) {
    return this.get("remote/open", [["w", this.id], ["to", target], ["steam", steam], ["name", b64("Staff")]]);
  }
  async queue(command: Json) {
    return this.get("remote/queue", [["w", this.id], ...(await this.upload(command))]);
  }
  async ack(id: string, status: string, message = "") {
    await this.sync({ acks: [[id, status, message]] });
  }
  async cancel(id: string) {
    await this.get("remote/cancel", [["w", this.id], ["c", id]]);
  }
  async endSession(id: string) {
    await this.get("remote/end", [["w", this.id], ["c", id]]);
  }
}

export class Tool extends Linked {
  readonly route: string = "JSON route";

  async call(method: string, path: string, body?: Json, token = this.token): Promise<Json> {
    const headers: Record<string, string> = { "content-type": "application/json" };
    if (token) headers.authorization = `Bearer ${token}`;
    const response = await this.world.fetch(new Request(BASE + path, { method, headers, body: body && JSON.stringify(body) }));
    const answer = (await response.json()) as Json;
    if (answer.ok !== (response.status === 200)) throw new Error(`${path}: ${response.status} with ok ${answer.ok}`);
    if (!answer.ok) throw new Refused(answer.code, answer.error);
    return answer;
  }
  async startPair(name: string, steam = OWNER, secret = SECRETS.pairingSecret): Promise<Json> {
    const answer = await this.call("POST", "/pair", { owner_steam_id: steam, pairing_secret: secret, name, address: "" }, "");
    return { ...answer, token: answer.server_token };
  }
  async paired(device: string) {
    return (await this.call("GET", `/pair?device=${device}`)).linked;
  }
  async sync({ since = 0, inbox = null, players = 4, hold = 0, list, looks, ...batch }: SyncOptions = {}) {
    if (list || looks || Object.keys(batch).length > 0) {
      const beat = [players, 32, this.started, this.remote ? 1 : 0, 50, 4.5, this.map];
      return this.call("POST", "/sync", { since, inbox: inbox ?? -1, wait: hold, list, looks, beat, batch });
    }
    return this.call("GET", `/sync?since=${since}&players=${players}&wait=${hold}${inbox === null || inbox < 0 ? "" : `&inbox=${inbox}`}`);
  }
  async change({ op, punishment, ...change }: Json) {
    if (op === "punish") await this.call("POST", "/punishments", change);
    else if (op === "revoke") await this.call("POST", `/punishments/${punishment}/revoke`, change);
    else if (op === "staff" && change.rank === "") await this.call("DELETE", `/staff/${change.steam}`, change);
    else if (op === "staff") await this.call("POST", "/staff", change);
    else throw new Error(`the JSON route has no ${op}`);
  }
  load(from = 0, to = 0) {
    return this.call("GET", `/load?from=${from}&to=${to}`);
  }
  history(steam: string) {
    return this.call("GET", `/history/${steam}`);
  }
  ask(action: string, payload: Json, steam = OWNER) {
    const body = { ...payload, id: randomUUID(), steam_id: steam, actor_name: "Owner" };
    if (action === "revoke_server") return this.call("POST", `/servers/${payload.server}/revoke`, body);
    if (action === "revoke_punishment") return this.call("POST", `/punishments/${payload.punishment}/revoke`, body);
    if (action === "change_config") return this.call("PATCH", "/config", body);
    return this.queue({ id: body.id, action, payload, steam, name: "Owner" });
  }
  openSession(target: string, steam: string) {
    return this.call("POST", "/remote-sessions", { target_server_id: target, steam_id: steam, actor_name: "Staff" });
  }
  queue({ session, target, steam, name, ...rest }: Json) {
    return this.call("POST", "/remote-commands", { ...rest, session_id: session, target_server_id: target, steam_id: steam, actor_name: name });
  }
  async ack(id: string, status: string, message = "") {
    await this.call("POST", `/remote-commands/${id}/ack`, { status, message });
  }
  async cancel(id: string) {
    await this.call("DELETE", `/remote-commands/${id}`, {});
  }
  async endSession(id: string) {
    await this.call("DELETE", `/remote-sessions/${id}`, {});
  }
}

const ORDER: Record<string, [string, string]> = {
  punish: ["p", "id type steam name reason expires created actor actor_name rank points everywhere"],
  revoke: ["r", "id punishment reason actor actor_name"],
  amend: ["a", "id punishment reason expires actor actor_name"],
  staff: ["s", "id steam name rank scope servers actor actor_name"],
  ranks: ["k", "id permissions actor actor_name"],
};
/** A change as the game sends it. */
const packed = (change: Json): Json => {
  const [kind, names] = ORDER[change.op];
  return [kind, ...names.split(" ").map((name) => (name === "everywhere" ? Number(change[name]) : change[name]))];
};

let nextSteam = 100;
export const steamId = () => `7656119800${String(nextSteam++).padStart(7, "0")}`;
export const ban = (world: World, more: Json = {}): Json => ({
  op: "punish",
  id: randomUUID(),
  type: "ban",
  steam: steamId(),
  name: "Zoë ✓",
  reason: "Prop spam",
  expires: 0,
  created: world.now,
  actor: OWNER,
  actor_name: "Owner",
  rank: "owner",
  points: 0,
  everywhere: true,
  ...more,
});
export const revoke = (punishment: string, more: Json = {}): Json => ({ op: "revoke", id: randomUUID(), punishment, reason: "Appealed", actor: OWNER, actor_name: "Owner", ...more });
export const staff = (steam: string, rank: string, more: Json = {}): Json => ({ op: "staff", id: randomUUID(), steam, name: "Mod", rank, scope: "global", servers: [], actor: OWNER, actor_name: "Owner", ...more });
export const ABILITIES = ["change_map", "restart_server", "toggle_module", "kick_player", "broadcast_message", "run_command", "change_settings", "change_rank"].map((action) => [action, ""]);
