// Every operation of the network. The routes (route.ts) read a request, find out who sends it and call one of these;
// the database is reached only through the Store interface.

import type {
  Ability,
  Audit,
  Command,
  CommandAction,
  CommandStatus,
  Config,
  HostMode,
  OwnerAction,
  Plan,
  Punishment,
  PunishmentType,
  Server,
  ServerDetails,
  ServerLive,
  ServerProfile,
  Session,
  Staff,
  Store,
} from "./adapter.ts";
import { bad, REMOVED, Refusal, SIGN_IN_EXPIRED } from "./answers.ts";
import { liveServer, publicCommand, publicServer, publicSession } from "./pack.ts";
import { DEFAULTS, isOnline, LIMITS, lookEveryMs, nextPollMs, worthWriting } from "./poll.ts";
import { deriveToken, HEX32, isSteamId, randomId, type Secrets, sha256Hex } from "./token.ts";

export const BAN_GLOBAL = "network.ban_global";
export const REMOTE_VIEW = "network.remote_view";
export const REMOTE_MANAGE = "network.remote_manage";
export const REMOTE_RESTART = "network.remote_restart";
const PERMISSIONS = [BAN_GLOBAL, "network.manage", REMOTE_VIEW, REMOTE_MANAGE, REMOTE_RESTART];

/** What one server may ask of another in a remote session. */
const ACTIONS: Record<Exclude<CommandAction, OwnerAction>, { permission: string; risky: boolean }> = {
  change_map: { permission: REMOTE_MANAGE, risky: true },
  toggle_module: { permission: REMOTE_MANAGE, risky: true },
  change_settings: { permission: REMOTE_MANAGE, risky: true },
  change_rank: { permission: REMOTE_MANAGE, risky: true },
  restart_server: { permission: REMOTE_RESTART, risky: true },
  kick_player: { permission: REMOTE_MANAGE, risky: false },
  broadcast_message: { permission: REMOTE_MANAGE, risky: false },
  run_command: { permission: REMOTE_MANAGE, risky: false },
};
/** What a server may want confirmed for itself. */
const OWN_ACTIONS: CommandAction[] = ["change_map", "toggle_module", "restart_server"];
const OWNER_ACTIONS: readonly string[] = ["change_staff", "change_config", "revoke_server", "revoke_punishment", "end_session"] satisfies OwnerAction[];
const isOwners = (action: CommandAction): action is OwnerAction => OWNER_ACTIONS.includes(action);
/** How far back removing a server undoes its punishments. */
const WINDOWS: Record<string, { ms: number | null; words: string }> = {
  none: { ms: null, words: "" },
  "1h": { ms: 3_600_000, words: " in the last hour" },
  "24h": { ms: 86_400_000, words: " in the last 24 hours" },
  "7d": { ms: 604_800_000, words: " in the last 7 days" },
  all: { ms: Number.MAX_SAFE_INTEGER, words: "" },
};
type ConfigChange = Partial<Omit<Config, "seq" | "active_servers">>;

export const SIGN_IN_MS = 5 * 60_000;
export const SESSION_MS = 30 * 60_000;
export const SESSION_IDLE_MS = 10 * 60_000;
export const SESSION_PER_MINUTE = 20;
export const CONFIRM_MS = 2 * 60_000;
export const COMMAND_MS = 60_000;
const AFTER_CHECK_IN_MS = 15_000;
export const RESTART_MS = 5 * 60_000;
const RUN_MS = 2 * 60_000;
export const MOST_HOLD_MS = 15_000;
const VIEW_MS = 60_000;
const MOST_LOOKS = 8;

const MOST_CHANGES = 500;
const MOST_ACKS = 50;
const MOST_ROWS = 500;
export const PAGE_ROWS = 500;
const MOST_LOG = 100;
const MOST_HISTORY = 200;
const MOST_TIME = 253_402_300_799_000;

const ID = /^[0-9a-f-]{1,64}$/;
const KEY = /^[a-z0-9_][a-z0-9_.-]{0,127}$/;
const MAP = /^[a-z0-9_-]{1,64}\.[a-z0-9_-]{1,64}$/;

const GONE = "This server isn't in the network any more.";
const EMPTY_PLAN: Plan = { punishments: [], staff: [], rank_permissions: null, profile: null, audit: [] };
const MODES: Record<HostMode, string> = { cf_free: "Cloudflare Free", cf_paid: "Cloudflare Paid", self_hosted: "Self-Hosted" };
/** The network's settings as the page names them. */
const SETTINGS: Partial<Record<keyof ConfigChange, { name: string; show: (value: unknown) => string }>> = {
  host_mode: { name: "Host mode", show: (value) => MODES[value as HostMode] },
  daily_budget: { name: "Requests per day", show: (value) => (value === 0 ? "No limit" : (value as number).toLocaleString("en")) },
  base_poll_ms: { name: "Poll interval", show: (value) => `${(value as number) / 1000} seconds` },
  confirm_all: { name: "Confirm every remote action", show: (value) => (value ? "On" : "Off") },
};

type Json = Record<string, unknown>;
export type Entry = Omit<Audit, "seq">;

export interface Beat {
  live: Omit<ServerLive, "poll_ms">;
  remote_enabled: boolean;
  /** The time in the signed request. */
  sent_at: number;
}

export interface Batch {
  changes: unknown[];
  acks: [string, string, string][];
  profile: Omit<ServerProfile, "remote_enabled"> | null;
  details: ServerDetails | null;
  /** Panel messages: [view, body] from the server someone looks from, and back from the one they look at. */
  asks: [string, string][];
  shows: [string, string][];
  /** The last message of each view this server, looked at, has taken in. */
  heard: [string, number][];
  /** Views closed here. */
  closed: string[];
}

/** One window on another server. */
export interface Look {
  view: string;
  target: string;
  steam: string;
  /** The last message it has. */
  got: number;
  sections: string;
}

export interface SyncRequest {
  cursor: number;
  /** The last inbox number the sender has, -1 for none. null: it doesn't want the inbox. */
  inbox: number | null;
  hold: number;
  /** The Steam ID of someone who looks at the server list, or "". */
  list: string;
  looks: Look[];
  beat: Beat | null;
  batch: Batch | null;
}

/** What each request already knows about its sender. */
export interface Caller {
  server: Server;
  seq: number;
  used: number;
}

export interface Options {
  store: Store;
  secrets: Secrets;
  /** The host mode of a new network. */
  mode: HostMode;
  now?: () => number;
  sleep?: (ms: number) => Promise<void>;
}

const text = (value: unknown, most: number): string | null =>
  typeof value === "string" && value.length <= most && value.isWellFormed() && !value.includes("\0") ? value : null;
const isObject = (value: unknown): value is Json => typeof value === "object" && value !== null && !Array.isArray(value);
const integer = (value: unknown, least: number, most: number): number | null =>
  typeof value === "number" && Number.isSafeInteger(value) && value >= least && value <= most ? value : null;
const isActor = (value: unknown): value is string => value === "console" || isSteamId(value);
const plural = (n: number, word: string) => `${n} ${word}${n === 1 ? "" : "s"}`;

export class Api {
  readonly store: Store;
  readonly secrets: Secrets;
  readonly now: () => number;
  readonly sleep: (ms: number) => Promise<void>;
  #mode: HostMode;
  #config: Config | null = null;
  #configSeq = -1;
  #key = "";
  #tokens = new Map<string, string>();
  // Requests not yet added to the store's count, the day they belong to and when counting them began
  #counted = 0;
  #countDay = "";
  #countSince = 0;

  constructor(options: Options) {
    this.store = options.store;
    this.secrets = options.secrets;
    this.#mode = options.mode;
    this.now = options.now ?? Date.now;
    this.sleep = options.sleep ?? ((ms) => new Promise((done) => setTimeout(done, ms)));
  }

  // ---- Who asks

  day(): string {
    return new Date(this.now()).toISOString().slice(0, 10);
  }

  /**
   * Signs the servers' tokens, the sign-in cookies and the pages' forms: TOKEN_SECRET, else 32 random bytes the backend made
   * on first use and keeps in its database.
   */
  async key(): Promise<string> {
    this.#key ||= this.secrets.tokenSecret || (await this.store.signingKey(randomId() + randomId()));
    return this.#key;
  }

  /** The sender's row and token. The route proves the request with the token before anything else happens. */
  async caller(serverId: string): Promise<(Caller & { token: string }) | null> {
    if (!HEX32.test(serverId)) return null;
    const { server, seq, used } = await this.store.glance(serverId, this.day());
    if (!server) return null;
    const known = `${serverId}|${server.token_salt}`;
    let token = this.#tokens.get(known);
    if (token === undefined) {
      token = await deriveToken(await this.key(), serverId, server.token_salt);
      if ((await sha256Hex(token)) !== server.token_hash) return null;
      if (this.#tokens.size > 1000) this.#tokens.clear();
      this.#tokens.set(known, token);
    }
    return { server, seq, used, token };
  }

  /** After the token was proven: a removed server is told so, everyone else is counted. */
  async admit(caller: Caller): Promise<void> {
    if (caller.server.status !== "active") throw new Refusal("revoked", REMOVED);
    const now = this.now();
    const day = this.day();
    if (this.#counted > 0 && (day !== this.#countDay || this.#counted >= 50 || now - this.#countSince >= 120_000)) {
      const requests = this.#counted;
      this.#counted = 0;
      await this.store.count(this.#countDay, requests);
      if (day === this.#countDay) caller.used += requests;
    }
    if (this.#counted === 0) {
      this.#countDay = day;
      this.#countSince = now;
    }
    this.#counted++;
    caller.used += this.#counted;
  }

  /** The configuration. Every change of it raises the store's seq, so one read at the same seq is still right. */
  async config(seq: number): Promise<Config> {
    if (this.#config && this.#configSeq === seq) return this.#config;
    const defaults = DEFAULTS[this.#mode];
    const config = await this.store.config({
      host_mode: this.#mode,
      ...defaults,
      owner_steam_id: this.secrets.ownerSteamId,
      main_server_id: "",
      rank_permissions: {},
      confirm_all: false,
      active_servers: 0,
      seq: 0,
    });
    // The owner is who the backend was set up for, whatever the database says
    this.#config = { ...config, owner_steam_id: this.secrets.ownerSteamId };
    this.#configSeq = seq;
    return this.#config;
  }

  async #freshConfig(): Promise<Config> {
    this.#configSeq = -1;
    return this.config(-1);
  }

  #publicConfig(config: Config) {
    return {
      host_mode: config.host_mode,
      daily_budget: config.daily_budget,
      base_poll_ms: config.base_poll_ms,
      owner_steam_id: config.owner_steam_id,
      main_server_id: config.main_server_id,
      rank_permissions: config.rank_permissions,
      confirm_all: config.confirm_all,
      active_servers: config.active_servers,
      service: this.store.name,
    };
  }

  // ---- Permissions

  /** The network permissions a player has on a server through their network rank. The network owner has all of them. */
  #permissions(steamId: string, serverId: string, config: Config, member: Staff | null): string[] {
    if (steamId === config.owner_steam_id) return PERMISSIONS;
    if (!member || member.rank_id === "" || (member.scope === "scoped" && !member.servers.includes(serverId))) return [];
    return config.rank_permissions[member.rank_id] ?? [];
  }

  async #has(steamId: string, serverId: string, config: Config, permission: string): Promise<boolean> {
    const member = steamId === config.owner_steam_id ? null : await this.store.staffMember(steamId);
    return this.#permissions(steamId, serverId, config, member).includes(permission);
  }

  // The server vouches for who its staff are and, without a network rank, for the rank they hold there
  #mayPunishEverywhere(actor: string, rank: string, serverId: string, config: Config, member: Staff | null): boolean {
    if (actor === "console" || rank === "owner") return true;
    if (this.#permissions(actor, serverId, config, member).includes(BAN_GLOBAL)) return true;
    return (config.rank_permissions[rank] ?? []).includes(BAN_GLOBAL);
  }

  // ---- Linking

  async pairStart(steam: string, name: string, address: string): Promise<{ device: string; server_id: string; token: string }> {
    if (steam !== this.secrets.ownerSteamId) throw new Refusal("denied", "Only the network owner can link a server, and that is another Steam account.");
    const title = (text(name, 128) ?? "").trim() || "Unnamed server";
    if (text(address, 128) === null) throw bad("the server's address");
    const now = this.now();
    const server_id = randomId();
    const salt = randomId();
    const token = await deriveToken(await this.key(), server_id, salt);
    const device = randomId();
    const detail = JSON.stringify({ server_id, salt, name: title, address });
    await this.store.addSignIn({ device, purpose: "pair", steam_id: steam, detail, response_nonce: "", expires_at: now + SIGN_IN_MS }, now);
    return { device, server_id, token };
  }

  /** Whether the sign-in for this token is done. Refused once it ran out. */
  async pairPoll(device: string, serverId: string, prove: (token: string) => Promise<boolean>): Promise<boolean> {
    const linked = await this.caller(serverId);
    if (linked) {
      if (!(await prove(linked.token))) throw new Refusal("auth", SIGN_IN_EXPIRED);
      return linked.server.status === "active";
    }
    const signIn = await this.store.signIn(device, this.now());
    if (!signIn || signIn.purpose !== "pair") throw new Refusal("auth", SIGN_IN_EXPIRED);
    const detail = JSON.parse(signIn.detail) as { server_id: string; salt: string };
    if (detail.server_id !== serverId || !(await prove(await deriveToken(await this.key(), serverId, detail.salt)))) throw new Refusal("auth", SIGN_IN_EXPIRED);
    return false;
  }

  /** After Steam confirmed the owner: the server joins. */
  async finishPairing(device: string, detail: string, steam: string): Promise<boolean> {
    const { server_id, salt, name, address } = JSON.parse(detail) as { server_id: string; salt: string; name: string; address: string };
    const now = this.now();
    await this.#freshConfig();
    const token_hash = await sha256Hex(await deriveToken(await this.key(), server_id, salt));
    const audit = this.#entry(`${server_id}-1`, "link", steam, "", server_id, "", `Linked ${name}.`, now);
    return this.store.finishPairing(device, { server_id, token_hash, token_salt: salt, name, address }, audit, now);
  }

  #entry(id: string, action: string, actor: string, actorName: string, origin: string, target: string, summary: string, now: number): Entry {
    return { id, action, actor_steam_id: actor, actor_name: actorName, origin_server_id: origin, target_steam_id: target, summary, created_at: now };
  }

  /** The server takes itself out of the network. */
  async leave(caller: Caller): Promise<Json> {
    const now = this.now();
    const { server_id, name } = caller.server;
    await this.store.revokeServer(server_id, null, this.#entry(`${server_id}-2`, "unlink", "console", "", server_id, "", `${name} left the network.`, now), now);
    return {};
  }

  // ---- Sync

  async sync(caller: Caller, request: SyncRequest): Promise<Json> {
    const { server } = caller;
    const started = this.now();
    let config = await this.config(caller.seq);
    let seq = caller.seq;
    let refused: [string, string, string][] = [];
    const players = request.beat ? request.beat.live.player_count : server.player_count;
    // While someone looks at an empty server it checks in like a full one
    const awake = players > 0 || server.viewed_until > started;
    const live = request.beat ? { ...request.beat.live, poll_ms: nextPollMs(config, caller.used, awake) } : null;
    // An older request that arrives late (or is sent again) must not bring an old state back
    const fresh = request.beat !== null && request.beat.sent_at > server.beat_at;

    let changed = false;
    if (request.batch || (fresh && request.beat!.remote_enabled !== server.remote_enabled)) {
      const remote = fresh ? request.beat!.remote_enabled : server.remote_enabled;
      refused = await this.#applyBatch(server, request.batch, remote, live, config, started);
      changed = true;
    }
    if (live && fresh && (worthWriting(server, live, config.host_mode, config.active_servers, started) || (request.batch?.details ?? null) !== null)) {
      const details = !request.beat!.remote_enabled ? null : (request.batch?.details ?? undefined);
      await this.store.touch(server.server_id, live, details, request.beat!.sent_at, started);
    }

    let inbox = server.inbox;
    const looks = new Map<Look, string>();
    if (request.looks.length > MOST_LOOKS) throw bad("too many looks");
    for (const look of request.looks) looks.set(look, await this.#look(server.server_id, look, config, started));
    const gone = request.batch ? await this.#carryMail(server.server_id, request.batch, started) : [];
    const watch = request.looks[0]?.target ?? "";
    if (changed || request.looks.length > 0) {
      const pulse = await this.store.pulse(server.server_id, "");
      seq = pulse.seq;
      inbox = pulse.inbox;
    }

    // Held open until something changes for this server. Never with an empty server nobody looks at: it asks rarely on purpose
    const quiet = () => request.cursor === seq && (request.inbox === null || request.inbox === inbox);
    const until = started + Math.min(request.hold, MOST_HOLD_MS);
    // Another request may have taken the news that a message waits for this window, but not the message
    let mail = false;
    for (const [look, why] of looks)
      if (why === "" && (await this.store.collect(look.view, "viewer", server.server_id, look.got)).length > 0) mail = true;
    let watched = -1;
    while (awake && !mail && quiet() && this.now() < until) {
      await this.sleep(Math.min(lookEveryMs(config.host_mode), Math.max(1, until - this.now())));
      const pulse = await this.store.pulse(server.server_id, watch);
      if (!pulse.active) throw new Refusal("revoked", REMOVED);
      seq = pulse.seq;
      inbox = pulse.inbox;
      if (watched >= 0 && pulse.watched !== watched) break;
      watched = pulse.watched;
    }

    config = await this.config(seq);
    const now = this.now();
    const answer: Json = { now, next_poll_ms: nextPollMs(config, caller.used, awake), used: caller.used };
    if (request.cursor > seq) return { ...answer, cursor: request.cursor, more: false, reset: true };
    if (request.batch) answer.refused = refused;
    if (gone.length > 0) answer.gone = gone;
    if (request.cursor < seq) {
      const changes = await this.store.changes(request.cursor, MOST_ROWS);
      answer.cursor = changes.cursor;
      answer.more = changes.more;
      answer.punishments = changes.punishments;
      answer.staff = changes.staff;
      answer.servers = changes.servers.map(publicServer);
      answer.audit = changes.audit;
      if (config.seq > request.cursor) answer.config = this.#publicConfig(config);
    } else {
      answer.cursor = seq;
      answer.more = false;
    }
    if (request.inbox !== null && request.inbox !== inbox) answer.inbox = await this.#inbox(server, live?.started_at ?? server.started_at, now);
    if (request.list !== "") Object.assign(answer, await this.#list(request.list, config, now));
    if (looks.size > 0) answer.looks = await Promise.all([...looks].map(([look, why]) => this.#show(server.server_id, look, why, config, now)));
    return answer;
  }

  /** Keeps a window on another server open. Answers why not, or "". */
  async #look(origin: string, look: Look, config: Config, now: number): Promise<string> {
    if (!(await this.#has(look.steam, look.target, config, REMOTE_VIEW))) return "Your network rank can't look at this server.";
    const target = await this.store.server(look.target);
    if (!target || target.status !== "active") return "This server isn't in the network any more.";
    if (!target.remote_enabled) return `Remote management is off on ${target.name}.`;
    const view = { view_id: look.view, origin_server_id: origin, target_server_id: look.target, steam_id: look.steam, sections: look.sections, until: now + VIEW_MS };
    await this.store.look(view, now + VIEW_MS / 2, now);
    return "";
  }

  async #show(origin: string, look: Look, why: string, config: Config, now: number): Promise<Json> {
    if (why !== "") return { view: look.view, refused: why };
    const target = await this.store.server(look.target);
    if (!target) return { view: look.view, refused: "This server isn't in the network any more." };
    const mail = await this.store.collect(look.view, "viewer", origin, look.got);
    return { view: look.view, live: liveServer(target, isOnline(target, config.host_mode, now), true), mail: mail.map((m) => [m.number, m.body]) };
  }

  /** Answers the views nobody looks through any more, so their target stops sending. */
  async #carryMail(here: string, batch: Batch, now: number): Promise<string[]> {
    const gone: string[] = [];
    for (const view of batch.closed) await this.store.closeView(view, here);
    for (const [view, got] of batch.heard) await this.store.collect(view, "target", here, got);
    // One message per view and direction, however many the server packed into the batch
    for (const [to, list] of [["target", batch.asks], ["viewer", batch.shows]] as const) {
      const byView = Map.groupBy(list, ([view]) => view);
      for (const [view, messages] of byView)
        if (!(await this.store.post(view, here, to, JSON.stringify(messages.map(([, body]) => body)), now)) && to === "viewer") gone.push(view);
    }
    return gone;
  }

  async #inbox(server: Server, boot: number, now: number): Promise<Json> {
    await this.store.expireCommands(now, "The server didn't answer in time.");
    // Its number first: what arrives while this is read raises it again and is asked for once more
    const current = (await this.store.glance(server.server_id, this.day())).server ?? server;
    const inbox = await this.store.inbox(server.server_id, now);
    const run: Command[] = [];
    for (const command of inbox.run) {
      if (isOwners(command.action)) continue;
      // It checked in with a new start time: the restart it accepted is done
      if (command.action === "restart_server" && command.status === "running" && command.boot > 0) {
        if (boot !== command.boot) await this.#finish(command, "succeeded", "It restarted and is back.", now);
        continue;
      }
      if (command.status === "queued") await this.store.advance(command.id, ["queued"], "running", "", now + RUN_MS, 0, now);
      run.push(command);
    }
    return {
      number: current.inbox,
      viewed: current.viewed_until > now,
      run: run.map((c) => ({ ...publicCommand(c), expires_in: Math.max(0, c.expires_at - now) })),
      sent: inbox.sent.map(publicCommand),
      sessions: inbox.sessions.map(publicSession),
      views: inbox.views.map((v) => ({ view: v.view_id, steam: v.steam_id, sections: v.sections, mail: inbox.mail.filter((m) => m.view_id === v.view_id).map((m) => [m.number, m.body]) })),
    };
  }

  async #list(viewer: string, config: Config, now: number): Promise<Json> {
    const servers = await this.store.servers();
    const answer: Json = { live: servers.filter((s) => s.status === "active").map((s) => liveServer(s, isOnline(s, config.host_mode, now), false)) };
    if (viewer === config.owner_steam_id) {
      answer.sessions = (await this.store.sessions(now)).map(publicSession);
      // In words: a setting's new value on another server is nothing for this one
      answer.commands = (await this.store.openCommands()).map((c) => ({ ...publicCommand(c), payload: {}, text: describe(c) }));
    }
    return answer;
  }

  // ---- Changes

  async #applyBatch(
    server: Server,
    batch: Batch | null,
    remote: boolean,
    live: ServerLive | null,
    config: Config,
    now: number,
  ): Promise<[string, string, string][]> {
    const changes = batch?.changes ?? [];
    const acks = batch?.acks ?? [];
    if (changes.length > MOST_CHANGES || acks.length > MOST_ACKS) throw bad("too many changes in one batch");
    const refused: [string, string, string][] = [];
    const plan: Plan = { punishments: [], staff: [], rank_permissions: null, profile: null, audit: [] };

    const read: Json[] = [];
    for (const change of changes) {
      if (!isObject(change) || typeof change.id !== "string" || !ID.test(change.id)) throw bad("a change without a proper id");
      read.push(change);
    }
    const ids = read.map((change) => change.id as string);
    const done = new Set(ids.length ? await this.store.applied(ids) : []);
    const named = read.flatMap((c) => (c.op === "punish" ? [c.id as string] : typeof c.punishment === "string" ? [c.punishment] : []));
    const known = new Map<string, Omit<Punishment, "seq">>();
    for (const punishment of named.length ? await this.store.punishments([...new Set(named)]) : []) known.set(punishment.id, punishment);
    const actors = read.filter((c) => c.op === "punish" && c.everywhere === true && isSteamId(c.actor)).map((c) => c.actor as string);
    const members = new Map<string, Staff>();
    for (const member of actors.length ? await this.store.staff([...new Set(actors)]) : []) members.set(member.steam_id, member);

    // One after the other on what the batch made so far, so a ban and its lift in one batch come out right
    const touched = new Map<string, Omit<Punishment, "seq">>();
    const staffed = new Map<string, Omit<Staff, "seq">>();
    for (const change of read) {
      const id = change.id as string;
      if (done.has(id)) continue;
      done.add(id);
      try {
        this.#change(change, id, server, config, known, members, touched, staffed, plan, now);
      } catch (error) {
        if (!(error instanceof Refusal)) throw error;
        refused.push([id, error.code, error.message]);
      }
    }
    plan.punishments = [...touched.values()];
    plan.staff = [...staffed.values()];

    const profile: ServerProfile = {
      name: batch?.profile?.name || server.name,
      address: batch?.profile?.address ?? server.address,
      gamemode: batch?.profile?.gamemode ?? server.gamemode,
      remote_enabled: remote,
      abilities: batch?.profile?.abilities ?? server.abilities,
      version: batch?.profile?.version ?? server.version,
      format: batch?.profile?.format ?? server.format,
    };
    const { name, address, gamemode, remote_enabled, abilities, version, format } = server;
    if (JSON.stringify(profile) !== JSON.stringify({ name, address, gamemode, remote_enabled, abilities, version, format })) plan.profile = profile;

    const results: { command: Command; status: CommandStatus; message: string }[] = [];
    for (const [id, status, message] of acks) {
      const command = await this.store.command(id);
      if (!command || command.target_server_id !== server.server_id || isOwners(command.action)) continue;
      results.push({ command, status: status as CommandStatus, message });
    }

    if (plan.punishments.length || plan.staff.length || plan.rank_permissions || plan.profile || plan.audit.length)
      if (!(await this.store.apply(server.server_id, plan, now))) throw new Refusal("revoked", REMOVED);

    if (server.remote_enabled && !remote) {
      const why = `Remote management was turned off on ${server.name}.`;
      await this.store.endSessions({ target_server_id: server.server_id }, why, now);
      await this.store.cancelFor(server.server_id, why, now);
    }
    for (const { command, status, message } of results) {
      if (status === "running")
        await this.store.advance(command.id, ["queued", "running"], "running", message, now + RESTART_MS, live?.started_at ?? server.started_at, now);
      else await this.#finish(command, status, message, now);
    }
    if (plan.staff.length || plan.rank_permissions) await this.#dropSessionsWithoutPermission(now);
    return refused;
  }

  /** Someone who lost their rank loses their open sessions with it. */
  async #dropSessionsWithoutPermission(now: number): Promise<void> {
    const open = await this.store.sessions(now);
    if (open.length === 0) return;
    const config = await this.#freshConfig();
    for (const session of open) {
      const allowed =
        (await this.#has(session.steam_id, session.target_server_id, config, REMOTE_MANAGE)) ||
        (await this.#has(session.steam_id, session.target_server_id, config, REMOTE_RESTART));
      if (!allowed) await this.store.endSessions({ session_id: session.session_id }, "Your rank no longer allows it.", now);
    }
  }

  #change(
    change: Json,
    id: string,
    server: Server,
    config: Config,
    known: Map<string, Omit<Punishment, "seq">>,
    members: Map<string, Staff>,
    touched: Map<string, Omit<Punishment, "seq">>,
    staffed: Map<string, Omit<Staff, "seq">>,
    plan: Plan,
    now: number,
  ): void {
    const actor = change.actor;
    const actorName = text(change.actor_name ?? "", 128);
    if (!isActor(actor) || actorName === null) throw bad("who made the change");
    const log = (action: string, target: string, summary: string) =>
      plan.audit.push(this.#entry(id, action, actor, actorName, server.server_id, target, summary, now));

    if (change.op === "punish") {
      const type = change.type as PunishmentType;
      const name = text(change.name ?? "", 128);
      const reason = text(change.reason, 256);
      const expires = integer(change.expires, 0, MOST_TIME);
      const created = integer(change.created, 1, MOST_TIME);
      const points = integer(change.points ?? 0, 0, 10);
      if (type !== "ban" && type !== "gag" && type !== "warn") throw bad("the punishment's type");
      if (!isSteamId(change.steam) || name === null || !reason || expires === null || created === null || points === null) throw bad("a punishment");
      if (type === "warn" ? points < 1 || expires !== 0 : points !== 0) throw bad("a punishment's points or end");
      const old = known.get(id);
      if (old) {
        if (old.origin_server_id !== server.server_id) throw new Refusal("conflict", "Another server already used this punishment ID.");
        return;
      }
      const everywhere = change.everywhere === true;
      if (everywhere && change.steam === config.owner_steam_id) throw new Refusal("denied", "The network owner can't be punished on the whole network.");
      if (everywhere && !this.#mayPunishEverywhere(actor, String(change.rank ?? ""), server.server_id, config, members.get(actor) ?? null))
        throw new Refusal("denied", "Your rank can't punish on the whole network, so this counts on this server only.");
      const punishment: Omit<Punishment, "seq"> = {
        id,
        type,
        target_steam_id: change.steam,
        target_name: name,
        reason,
        expires_at: expires,
        actor_steam_id: actor,
        actor_name: actorName,
        origin_server_id: server.server_id,
        target_server_id: everywhere ? null : server.server_id,
        points,
        revoked: false,
        revoked_by: "",
        revoke_reason: "",
        created_at: Math.min(created, now),
        received_at: now,
        updated_at: now,
      };
      known.set(id, punishment);
      touched.set(id, punishment);
      log(type, change.steam, `${everywhere ? "Whole network" : "This server"}: ${reason}`);
      return;
    }

    if (change.op === "revoke" || change.op === "amend") {
      const old = typeof change.punishment === "string" ? known.get(change.punishment) : undefined;
      const reason = text(change.reason, 256);
      if (!old) throw new Refusal("missing", "The network has no such punishment.");
      if (!reason) throw bad("the reason");
      if (old.origin_server_id !== server.server_id) throw new Refusal("denied", "Only the server that made a punishment, or the network owner, can change it for everyone.");
      if (old.revoked) return;
      let next: Omit<Punishment, "seq">;
      if (change.op === "revoke") next = { ...old, revoked: true, revoked_by: actor, revoke_reason: reason, updated_at: now };
      else {
        const expires = integer(change.expires, 0, MOST_TIME);
        if (expires === null || (old.type === "warn" && expires !== 0)) throw bad("the new end");
        next = { ...old, reason, expires_at: expires, updated_at: now };
      }
      known.set(old.id, next);
      touched.set(old.id, next);
      log(change.op === "revoke" ? `un${old.type}` : "amend", old.target_steam_id, reason);
      return;
    }

    if (change.op !== "staff" && change.op !== "ranks") throw bad("an unknown kind of change");
    if (config.main_server_id !== server.server_id)
      throw new Refusal("denied", config.main_server_id === "" ? "The network has no main server. The owner chooses one under Sync & Settings." : "Network ranks are given and removed on the main server.");

    if (change.op === "ranks") {
      if (!isObject(change.permissions) || Object.keys(change.permissions).length > 64) throw bad("the rank permissions");
      const permissions: Record<string, string[]> = {};
      for (const [rank, held] of Object.entries(change.permissions)) {
        if (!KEY.test(rank) || !Array.isArray(held)) throw bad("the rank permissions");
        const kept = PERMISSIONS.filter((permission) => held.includes(permission));
        if (kept.length) permissions[rank] = kept;
      }
      plan.rank_permissions = permissions;
      log("ranks", "", "Changed which ranks hold network permissions.");
      return;
    }

    const rank = text(change.rank, 64);
    const name = text(change.name ?? "", 128);
    const servers = change.servers ?? [];
    if (!isSteamId(change.steam) || name === null || rank === null || (rank !== "" && !KEY.test(rank)) || rank === "owner" || rank === "player") throw bad("the staff member or rank");
    if (change.scope !== "global" && change.scope !== "scoped") throw bad("the scope");
    if (!Array.isArray(servers) || servers.length > 200 || servers.some((s) => typeof s !== "string" || !HEX32.test(s))) throw bad("the servers");
    if (change.steam === config.owner_steam_id) throw new Refusal("denied", "The network owner doesn't need a network rank.");
    if (rank !== "" && change.scope === "scoped" && servers.length === 0) throw bad("a rank on no server");
    const scoped = rank !== "" && change.scope === "scoped";
    staffed.set(change.steam, {
      steam_id: change.steam,
      name,
      rank_id: rank,
      scope: scoped ? "scoped" : "global",
      servers: scoped ? [...new Set(servers as string[])] : [],
      origin_server_id: server.server_id,
      updated_by: actor,
      updated_at: now,
    });
    log(rank === "" ? "unstaff" : "staff", change.steam, rank === "" ? "Removed from every server." : `${rank} on ${scoped ? plural(new Set(servers).size, "server") : "all servers"}.`);
  }

  // ---- Loading everything

  async load(caller: Caller, from: number, to: number): Promise<Json> {
    const now = this.now();
    if (to > 0) return { punishments: await this.store.loadPage(from, to, now) };
    const plan = await this.store.loadPlan(now, PAGE_ROWS);
    // Read after the plan's seq: anything newer comes again with the changes, which is harmless
    const [staff, servers, audit, config] = await Promise.all([this.store.loadStaff(), this.store.servers(), this.store.loadAudit(MOST_LOG), this.config(caller.seq)]);
    return { ...plan, staff, servers: servers.map(publicServer), audit, config: this.#publicConfig(config) };
  }

  async history(steam: string): Promise<Json> {
    if (!isSteamId(steam)) throw bad("the Steam ID");
    return { steam_id: steam, punishments: await this.store.history(steam, MOST_HISTORY) };
  }

  async serverList(caller: Caller): Promise<Json> {
    const now = this.now();
    const config = await this.config(caller.seq);
    const servers = await this.store.servers();
    return { servers: servers.map((s) => ({ ...publicServer(s), ...liveServer(s, isOnline(s, config.host_mode, now), false) })) };
  }

  // ---- What only the network owner does. Asked for by any server, proven on the confirmation page, done here

  /** The request checked against the network as it is now, with the names that the page and the log show. */
  async #ownerPayload(action: OwnerAction, p: Json, here: Server, config: Config, now: number): Promise<Json> {
    switch (action) {
      case "change_staff":
        this.#staffPlan(p, "", "", "", here, config, now);
        return p;
      case "change_config": {
        const change = await this.#configChange(p, config);
        if (Object.keys(change).length === 0) throw new Refusal("conflict", "Nothing would change.");
        return change.main_server_id ? { ...p, main_name: (await this.#target(change.main_server_id)).name } : p;
      }
      case "revoke_server":
        return { ...p, name: (await this.#target(p.server)).name };
      case "revoke_punishment": {
        const old = await this.#punishment(p.punishment);
        if (old.revoked) throw new Refusal("conflict", "This punishment was lifted already.");
        return { ...p, type: old.type, steam: old.target_steam_id, name: old.target_name };
      }
      case "end_session": {
        const session = await this.store.session(p.session as string);
        if (!session || session.ended !== "" || session.expires_at <= now) throw new Refusal("missing", "There is no such remote session.");
        return { ...p, steam: session.steam_id, name: session.actor_name };
      }
    }
  }

  /** What the page lists: everything the owner needs to know before Confirm, as it is now. */
  async #ownerDetails(command: Command, config: Config): Promise<[string, string][]> {
    const p = JSON.parse(command.payload_json) as Json;
    const server = async (id: string) => {
      const found = id === "" ? null : await this.store.server(id);
      // Its first digits too: a server chooses its own name
      return found ? `${found.name} (${id.slice(0, 8)})` : "(none)";
    };
    switch (command.action) {
      case "change_config": {
        const change = await this.#configChange(p, config);
        const lines: [string, string][] = [];
        for (const key of Object.keys(change) as (keyof ConfigChange)[]) {
          if (key === "main_server_id") lines.push(["Main server", `${await server(config.main_server_id)}  →  ${await server(change.main_server_id!)}`]);
          else lines.push([SETTINGS[key]!.name, `${SETTINGS[key]!.show(config[key])}  →  ${SETTINGS[key]!.show(change[key])}`]);
        }
        return lines;
      }
      case "revoke_server": {
        const id = p.server as string;
        const since = this.#since(command);
        const undone = since === null ? 0 : await this.store.undoable(id, since);
        const lines: [string, string][] = [["Server", await server(id)], ["Punishments it undoes", since === null ? "None, they all stay" : `${undone}, on every server`]];
        if (config.main_server_id === id) lines.push(["Main server", "Yes. Choose another one afterwards"]);
        return lines;
      }
      case "revoke_punishment": {
        const old = await this.#punishment(p.punishment);
        return [["Player", `${old.target_name} (${old.target_steam_id})`.trim()], ["Given for", old.reason], ["Given on", `${await server(old.origin_server_id)}, by ${old.actor_name || old.actor_steam_id}`], ["Why undo it", p.reason as string]];
      }
      case "end_session": {
        const session = await this.store.session(p.session as string);
        return session ? [["Of", `${session.actor_name} (${session.steam_id})`], ["From", await server(session.origin_server_id)], ["To", await server(session.target_server_id)]] : [];
      }
      case "change_staff": {
        const servers = p.scope === "scoped" ? (p.servers as string[]) : [];
        return servers.length ? [["Servers", (await Promise.all(servers.map(server))).join(", ")]] : [];
      }
      default:
        return [];
    }
  }

  /** Does it, once, after the owner pressed Confirm. */
  async #runOwner(command: Command, here: Server, config: Config, now: number): Promise<boolean> {
    // Taken first, so that two presses can't both do it
    if (!(await this.store.advance(command.id, ["waiting"], "running", "", now + RUN_MS, 0, now))) return false;
    try {
      const message = await this.#own(command, here, config, now);
      await this.store.advance(command.id, ["running"], "succeeded", message, 0, 0, now);
      return true;
    } catch (error) {
      const why = error instanceof Refusal ? error.message : "The network's database didn't answer.";
      await this.store.advance(command.id, ["running"], "failed", why, 0, 0, now);
      throw error;
    }
  }

  async #own(command: Command, here: Server, config: Config, now: number): Promise<string> {
    const p = JSON.parse(command.payload_json) as Json;
    const { actor_steam_id: owner, actor_name: name } = command;
    const entry = (action: string, player: string, summary: string) => this.#entry(`${command.id}-2`, action, owner, name, here.server_id, player, summary, now);
    switch (command.action) {
      case "change_config": {
        const change = await this.#configChange(p, config);
        if (Object.keys(change).length === 0) return "Nothing was left to change.";
        await this.store.configure(change, entry("config", "", `Changed ${Object.keys(change).join(", ")}.`));
        this.#configSeq = -1;
        return "Saved for the whole network.";
      }
      case "revoke_server": {
        const undone = await this.store.revokeServer(p.server as string, this.#since(command), entry("revoke_server", "", describe(command)), now);
        if (undone === false) throw new Refusal("missing", GONE);
        return `${p.name} was removed from the network.${undone > 0 ? ` ${plural(undone, "punishment")} of it ${undone === 1 ? "was" : "were"} undone.` : ""}`;
      }
      case "revoke_punishment": {
        const old = await this.#punishment(p.punishment);
        if (old.revoked) return "It was lifted already.";
        const punishments = [{ ...old, revoked: true, revoked_by: owner, revoke_reason: p.reason as string, updated_at: now }];
        await this.#write(here, { ...EMPTY_PLAN, punishments, audit: [entry(`un${old.type}`, old.target_steam_id, p.reason as string)] }, now);
        return "Undone on every server.";
      }
      case "end_session":
        await this.store.endSessions({ session_id: p.session as string }, "The network owner ended it.", now);
        await this.#log(here.server_id, entry("end_session", p.steam as string, describe(command)), now);
        return "The remote session ended.";
      default:
        await this.#write(here, this.#staffPlan(p, `${command.id}-2`, owner, name, here, config, now), now);
        await this.#dropSessionsWithoutPermission(now);
        return "Changed.";
    }
  }

  async #write(here: Server, plan: Plan, now: number): Promise<void> {
    if (!(await this.store.apply(here.server_id, plan, now))) throw new Refusal("revoked", REMOVED);
  }

  async #punishment(id: unknown): Promise<Punishment> {
    const [found] = await this.store.punishments([id as string]);
    if (!found) throw new Refusal("missing", "The network has no such punishment.");
    return found;
  }

  /** From when on removing the server undoes its punishments, counted from when it was asked. null: it undoes none. */
  #since(command: Command): number | null {
    const { window } = JSON.parse(command.payload_json) as { window: string };
    const { ms } = WINDOWS[window];
    return ms === null ? null : Math.max(0, command.created_at - ms);
  }

  // The owner proves who they are on the page, so this counts wherever it is asked for
  #staffPlan(p: Json, id: string, actor: string, name: string, here: Server, config: Config, now: number): Plan {
    const plan: Plan = { ...EMPTY_PLAN, audit: [] };
    const staffed = new Map<string, Omit<Staff, "seq">>();
    this.#change({ ...p, op: "staff", actor: actor || config.owner_steam_id, actor_name: name }, id, here, { ...config, main_server_id: here.server_id }, new Map(), new Map(), new Map(), staffed, plan, now);
    plan.staff = [...staffed.values()];
    return plan;
  }

  /** What the asked settings would change, checked. A new host mode brings its own budget and interval. */
  async #configChange(p: Json, config: Config): Promise<ConfigChange> {
    const change: ConfigChange = {};
    const mode = (p.host_mode ?? config.host_mode) as HostMode;
    if (!Object.hasOwn(DEFAULTS, mode)) throw bad("the host mode");
    if (mode !== config.host_mode) Object.assign(change, { host_mode: mode, ...DEFAULTS[mode] });
    const { budget, base } = LIMITS[mode];
    if (p.daily_budget !== undefined && mode !== "self_hosted") {
      const value = integer(p.daily_budget, budget[0], budget[1]);
      if (value === null) throw new Refusal("bad", `The daily budget is ${budget[0].toLocaleString("en")} to ${budget[1].toLocaleString("en")} requests.`);
      change.daily_budget = value;
    }
    if (p.base_poll_ms !== undefined) {
      const value = integer(p.base_poll_ms, base[0], base[1]);
      if (value === null) throw new Refusal("bad", `The poll interval is ${base[0] / 1000} to ${base[1] / 1000} seconds.`);
      change.base_poll_ms = value;
    }
    if (p.main_server_id !== undefined) {
      const main = typeof p.main_server_id === "string" && HEX32.test(p.main_server_id) ? await this.store.server(p.main_server_id) : null;
      if (!main || main.status !== "active") throw new Refusal("missing", "The main server must be a linked server.");
      change.main_server_id = main.server_id;
    }
    if (p.confirm_all !== undefined) {
      if (typeof p.confirm_all !== "boolean") throw bad("confirm_all");
      change.confirm_all = p.confirm_all;
    }
    return Object.fromEntries(Object.entries(change).filter(([key, value]) => config[key as keyof Config] !== value)) as ConfigChange;
  }

  // ---- Remote management

  async #target(id: unknown): Promise<Server> {
    const target = typeof id === "string" && HEX32.test(id) ? await this.store.server(id) : null;
    if (!target || target.status !== "active") throw new Refusal("missing", GONE);
    return target;
  }

  /** Starts the Steam sign-in that opens a remote session from this server to `to`. */
  async openSession(caller: Caller, to: string, steam: string, name: string): Promise<{ device: string }> {
    if (!isSteamId(steam) || text(name, 128) === null) throw bad("the staff member");
    const now = this.now();
    const target = await this.#target(to);
    if (target.server_id === caller.server.server_id) throw new Refusal("conflict", "You are on this server. Its own actions need no remote session.");
    if (!target.remote_enabled) throw new Refusal("conflict", `Remote management is off on ${target.name}.`);
    const config = await this.config(caller.seq);
    if (!(await this.#has(steam, to, config, REMOTE_MANAGE)) && !(await this.#has(steam, to, config, REMOTE_RESTART)))
      throw new Refusal("denied", `Your network rank can't manage ${target.name}.`);
    const device = randomId();
    const detail = JSON.stringify({ origin: caller.server.server_id, origin_name: caller.server.name, target: to, target_name: target.name, name });
    await this.store.addSignIn({ device, purpose: "remote", steam_id: steam, detail, response_nonce: "", expires_at: now + SIGN_IN_MS }, now);
    return { device };
  }

  async finishSession(device: string, detail: string, steam: string): Promise<boolean> {
    const { origin, target, target_name, name } = JSON.parse(detail) as { origin: string; target: string; target_name: string; name: string };
    const now = this.now();
    const session: Session = {
      session_id: randomId(),
      steam_id: steam,
      actor_name: name,
      origin_server_id: origin,
      target_server_id: target,
      created_at: now,
      expires_at: now + SESSION_MS,
      last_used_at: now,
      window_at: now,
      window_count: 0,
      ended: "",
    };
    return this.store.finishSession(device, session, this.#entry(`${session.session_id}-1`, "remote_session", steam, name, origin, "", `Opened a remote session to ${target_name}.`, now), now);
  }

  async queue(caller: Caller, body: Json): Promise<Json> {
    const now = this.now();
    const here = caller.server;
    const action = body.action as CommandAction;
    if (typeof body.id !== "string" || !ID.test(body.id)) throw bad("the command's id");
    if (!Object.hasOwn(ACTIONS, action) && !isOwners(action)) throw bad("the action");
    let payload = readPayload(action, body.payload);
    const config = await this.config(caller.seq);
    const command: Command = {
      id: body.id,
      target_server_id: here.server_id,
      origin_server_id: here.server_id,
      session_id: "",
      actor_steam_id: "",
      actor_name: "",
      action,
      payload_json: JSON.stringify(payload),
      status: "waiting",
      result_message: "",
      created_at: now,
      expires_at: now + CONFIRM_MS,
      completed_at: 0,
      boot: 0,
    };

    if (body.session === undefined || body.session === "") {
      // This server's own action, which its owner wants confirmed, or one of the network owner's. The server only names the
      // person: nothing happens until that Steam account presses Confirm
      if (!isOwners(action) && !OWN_ACTIONS.includes(action)) throw new Refusal("denied", "Actions on another server need a remote session. Sign in with Steam first.");
      const name = text(body.name ?? "", 128);
      if (!isSteamId(body.steam) || name === null) throw bad("the staff member");
      if (isOwners(action)) {
        if (body.steam !== config.owner_steam_id) throw new Refusal("denied", "Only the network owner can do this, and that is another Steam account.");
        payload = await this.#ownerPayload(action, payload, here, config, now);
        command.payload_json = JSON.stringify(payload);
      }
      command.actor_steam_id = body.steam;
      command.actor_name = name;
    } else {
      const session = typeof body.session === "string" && HEX32.test(body.session) ? await this.store.session(body.session) : null;
      if (!session || session.origin_server_id !== here.server_id) throw new Refusal("denied", "There is no such remote session. Sign in with Steam first.");
      if (session.ended !== "" || session.expires_at <= now || session.last_used_at + SESSION_IDLE_MS <= now)
        throw new Refusal("denied", "The remote session ended. Sign in with Steam again.");
      if (isOwners(action)) throw bad("the action");
      const rule = ACTIONS[action];
      if (body.target !== undefined && body.target !== session.target_server_id) throw new Refusal("denied", "This remote session is for another server.");
      const target = await this.#target(session.target_server_id);
      if (!target.remote_enabled) throw new Refusal("conflict", `Remote management is off on ${target.name}.`);
      if (!(await this.#has(session.steam_id, target.server_id, config, rule.permission))) throw new Refusal("denied", `Your network rank can't do this on ${target.name}.`);
      const ability = target.abilities.find((a) => a.action === action);
      if (!ability || ability.why !== "") throw new Refusal("conflict", ability?.why || `${target.name} doesn't support this action.`);
      command.target_server_id = target.server_id;
      command.session_id = session.session_id;
      command.actor_steam_id = session.steam_id;
      command.actor_name = session.actor_name;
      if (!rule.risky && !config.confirm_all) {
        command.status = "queued";
        command.expires_at = this.#runBy(target, config, now);
      }
    }

    const queued = await this.store.queue(command, SESSION_IDLE_MS, SESSION_PER_MINUTE, now);
    if (queued === "limit") {
      const why = `More than ${SESSION_PER_MINUTE} commands in a minute.`;
      await this.store.endSessions({ session_id: command.session_id }, why, now);
      await this.#log(here.server_id, this.#entry(`${command.session_id}-2`, "remote_limit", command.actor_steam_id, command.actor_name, here.server_id, "", `A remote session was ended: ${why}`, now), now);
      throw new Refusal("limit", "Too many commands in one minute. The remote session was ended and the network owner is told.");
    }
    if (queued === "closed") throw new Refusal("denied", "The remote session ended. Sign in with Steam again.");
    const stored = queued === "again" ? await this.store.command(command.id) : command;
    if (!stored || stored.origin_server_id !== here.server_id) throw new Refusal("conflict", "This command ID is already used.");
    const what = stored.status === "waiting" ? `Asked for, not confirmed yet: ${describe(stored)}` : describe(stored);
    await this.#log(here.server_id, this.#entry(`${stored.id}-1`, stored.action, stored.actor_steam_id, stored.actor_name, here.server_id, payloadPlayer(stored), what, now), now);
    return { command: publicCommand(stored), confirm: stored.status === "waiting" };
  }

  async #log(serverId: string, entry: Entry, now: number): Promise<void> {
    await this.store.apply(serverId, { ...EMPTY_PLAN, audit: [entry] }, now);
  }

  /** Until when a queued command may start: 60 seconds, or a little after the next check-in of a server that is online but asks rarely. */
  #runBy(target: Server, config: Config, now: number): number {
    return now + (isOnline(target, config.host_mode, now) ? Math.max(COMMAND_MS, target.poll_ms + AFTER_CHECK_IN_MS) : COMMAND_MS);
  }

  async #finish(command: Command, status: CommandStatus, message: string, now: number): Promise<void> {
    if (!(await this.store.advance(command.id, ["queued", "running"], status, message, 0, 0, now))) return;
    const result = `${describe(command)} ${status === "succeeded" ? "Done" : "Failed"}${message ? `: ${message}` : "."}`;
    await this.#log(command.target_server_id, this.#entry(`${command.id}-2`, command.action, command.actor_steam_id, command.actor_name, command.origin_server_id, payloadPlayer(command), result, now), now);
  }

  /** What the confirmation page shows. Null once there is nothing to confirm. */
  async confirmation(id: string): Promise<{ command: Command; what: string; details: [string, string][]; target: string; origin: string; local: boolean } | null> {
    const command = ID.test(id) ? await this.store.command(id) : null;
    if (!command || command.status !== "waiting" || command.expires_at <= this.now()) return null;
    const [target, origin] = await Promise.all([this.store.server(command.target_server_id), this.store.server(command.origin_server_id)]);
    if (!target || !origin || target.status !== "active" || origin.status !== "active") return null;
    if (isOwners(command.action)) return { command, what: describe(command), details: await this.#ownerDetails(command, await this.#freshConfig()), target: "The whole network", origin: origin.name, local: false };
    return { command, what: describe(command), details: detailsOf(command), target: target.name, origin: origin.name, local: target.server_id === origin.server_id };
  }

  /** The person who gave the command pressed Confirm. Everything is checked again: time has passed. */
  async confirm(id: string, steam: string): Promise<boolean> {
    const now = this.now();
    const shown = await this.confirmation(id);
    if (!shown || shown.command.actor_steam_id !== steam) return false;
    const { command } = shown;
    const config = await this.#freshConfig();
    const target = await this.#target(command.target_server_id);
    if (isOwners(command.action)) return steam === config.owner_steam_id && this.#runOwner(command, target, config, now);
    if (!shown.local) {
      const session = await this.store.session(command.session_id);
      if (!session || session.ended !== "" || session.expires_at <= now) return false;
      if (!target.remote_enabled || !(await this.#has(steam, target.server_id, config, ACTIONS[command.action].permission))) return false;
    }
    return this.store.confirm(id, this.#runBy(target, config, now), now);
  }

  async cancel(caller: Caller, id: string): Promise<Json> {
    const command = ID.test(id) ? await this.store.command(id) : null;
    const here = caller.server.server_id;
    if (!command || (command.origin_server_id !== here && command.target_server_id !== here)) throw new Refusal("missing", "There is no such command.");
    if (!(await this.store.advance(id, ["waiting", "queued"], "cancelled", "Cancelled.", 0, 0, this.now()))) throw new Refusal("conflict", "It is too late to cancel this.");
    return {};
  }

  /** The server a session started on or acts on can end it. The network owner ends any other with "end_session". */
  async endSession(caller: Caller, id: string): Promise<Json> {
    const session = HEX32.test(id) ? await this.store.session(id) : null;
    const here = caller.server.server_id;
    if (!session || (session.origin_server_id !== here && session.target_server_id !== here))
      throw new Refusal("missing", "There is no such remote session.");
    await this.store.endSessions({ session_id: id }, "Ended.", this.now());
    return {};
  }
}

const MOST_SETTINGS = 50;
/** How a setting changes: "" to the new value, reset to its default, one list item added or removed, or one rank's own value. */
const HOW = /^(reset|add|remove|(rank|reset):[a-z0-9_.-]{1,64})?$/;
const RANK_COMMANDS = ["rank", "group", "user"];

const isLine = (value: unknown, most: number): value is string => text(value, most) !== null && (value as string).trim() !== "" && !/[\r\n]/.test(value as string);

/** A command's payload with exactly its own fields, or a refusal. */
function readPayload(action: CommandAction, payload: unknown): Json {
  const from = isObject(payload) ? payload : {};
  switch (action) {
    case "change_map":
      if (typeof from.map !== "string" || !MAP.test(from.map)) throw bad("the map, like facepunch.flatgrass");
      return { map: from.map };
    case "toggle_module":
      if (typeof from.module !== "string" || !KEY.test(from.module) || typeof from.enabled !== "boolean") throw bad("the module");
      return { module: from.module, enabled: from.enabled };
    case "restart_server": {
      const delay = integer(from.delay ?? 0, 0, 300);
      if (delay === null) throw bad("the countdown");
      return { delay };
    }
    case "change_settings": {
      const changes = from.changes;
      if (!Array.isArray(changes) || changes.length < 1 || changes.length > MOST_SETTINGS) throw bad("the settings");
      for (const change of changes as unknown[])
        if (!Array.isArray(change) || change.length < 3 || change.length > 4 || typeof change[0] !== "string" || !KEY.test(change[0]) || text(change[1], 8000) === null || text(change[2], 8000) === null || (change.length === 4 && !HOW.test(change[3] as string))) throw bad("the settings");
      return { changes };
    }
    case "change_rank":
      if (!RANK_COMMANDS.includes(from.command as string) || !Array.isArray(from.arguments) || from.arguments.length < 1 || from.arguments.length > 8 || !from.arguments.every((a) => isLine(a, 256))) throw bad("the rank change");
      return { command: from.command, arguments: from.arguments };
    case "change_staff":
      return { steam: from.steam, name: from.name, rank: from.rank, scope: from.scope, servers: from.servers };
    case "change_config":
      return { host_mode: from.host_mode, daily_budget: from.daily_budget, base_poll_ms: from.base_poll_ms, main_server_id: from.main_server_id, confirm_all: from.confirm_all };
    case "revoke_server":
      if (!HEX32.test(from.server as string) || typeof from.window !== "string" || !Object.hasOwn(WINDOWS, from.window)) throw bad("the server or the window");
      return { server: from.server, window: from.window };
    case "revoke_punishment":
      if (typeof from.punishment !== "string" || !ID.test(from.punishment) || !isLine(from.reason ?? "Undone by the network owner.", 256)) throw bad("the punishment or reason");
      return { punishment: from.punishment, reason: from.reason ?? "Undone by the network owner." };
    case "end_session":
      if (!HEX32.test(from.session as string)) throw bad("the remote session");
      return { session: from.session };
    case "kick_player":
      if (!isSteamId(from.steam) || !isLine(from.reason ?? "No reason given.", 256)) throw bad("the player or reason");
      return { steam: from.steam, reason: from.reason ?? "No reason given." };
    case "broadcast_message":
      if (!isLine(from.text, 256)) throw bad("the message");
      return { text: from.text };
    case "run_command":
      if (!isLine(from.line, 512)) throw bad("the command");
      return { line: from.line };
  }
}

const payloadPlayer = (command: Command): string => {
  const { steam } = JSON.parse(command.payload_json) as { steam?: string };
  return steam ?? "";
};

/** A stored command in one sentence. */
export function describe(command: Pick<Command, "action" | "payload_json">): string {
  const p = JSON.parse(command.payload_json) as { map: string; module: string; enabled: boolean; delay: number; steam: string; reason: string; text: string; line: string; changes: unknown[]; command: string; arguments: string[]; rank: string; name: string; scope: string; servers: string[]; window: string; type: string; main_name?: string };
  switch (command.action) {
    case "change_map":
      return `Change the map to ${p.map}.`;
    case "toggle_module":
      return `Turn the module ${p.module} ${p.enabled ? "on" : "off"}.`;
    case "restart_server":
      return p.delay > 0 ? `Restart the server after ${p.delay} seconds.` : "Restart the server now.";
    case "change_settings":
      return `Change ${plural(p.changes.length, "setting")}.`;
    case "change_rank":
      return `Change ranks: /${[p.command, ...p.arguments].join(" ")}`;
    case "change_staff":
      return p.rank === "" ? `Remove ${p.name || p.steam} (${p.steam}) from the network's staff.` : `Give ${p.name || p.steam} (${p.steam}) the network rank ${p.rank} on ${p.scope === "scoped" ? plural(p.servers.length, "server") : "all servers"}.`;
    case "change_config":
      // The name comes with the id: more than those two is another setting
      if (p.main_name && Object.keys(p).length === 2) return `Make ${p.main_name} the main server.`;
      return p.main_name ? `Change the network's settings and make ${p.main_name} the main server.` : "Change the network's settings.";
    case "revoke_server":
      return `Remove ${p.name} from the network${p.window === "none" ? "" : ` and undo every punishment it made${WINDOWS[p.window].words}`}.`;
    case "revoke_punishment":
      return `Undo the ${p.type} of ${p.name || p.steam} on the whole network.`;
    case "end_session":
      return `End the remote session of ${p.name || p.steam}.`;
    case "kick_player":
      return `Kick ${p.steam}: ${p.reason}`;
    case "broadcast_message":
      return `Announce: ${p.text}`;
    case "run_command":
      return `Run /${p.line.replace(/^\//, "")}`;
  }
}

/** What the page lists under it: every setting with its old and new value. */
function detailsOf(command: Command): [string, string][] {
  if (command.action !== "change_settings") return [];
  const short = (value: string) => (value === "" ? "(empty)" : value.length > 200 ? `${value.slice(0, 200)}… (${value.length} characters)` : value);
  const { changes } = JSON.parse(command.payload_json) as { changes: [string, string, string, string?][] };
  return changes.map(([key, from, to, how = ""]) => {
    const [what, rank] = how.split(":");
    if (how === "add" || how === "remove") return [key, `${how === "add" ? "Add" : "Remove"} ${short(to)}`];
    return [rank ? `${key} for ${rank}` : key, `${short(from)}  →  ${what === "reset" ? (rank ? "(the server's value)" : "(the default)") : short(to)}`];
  });
}

/** Reads the state of `b`: [players, most, started at, remote management, tickrate, frame ms, map]. */
export function readBeat(value: unknown, sentAt: number): Beat {
  if (!Array.isArray(value) || value.length !== 7) throw bad("b");
  const [players, most, started, remote, tick, frame, map] = value as unknown[];
  const n = (v: unknown, top: number) => (typeof v === "number" && Number.isFinite(v) && v >= 0 && v <= top ? v : null);
  const live = { player_count: n(players, 1024), max_players: n(most, 1024), started_at: n(started, MOST_TIME), tickrate: n(tick, 10_000), avg_frame_ms: n(frame, 100_000), current_map: text(map, 128) };
  if (Object.values(live).some((v) => v === null) || (remote !== 0 && remote !== 1)) throw bad("b");
  return { live: live as Beat["live"], remote_enabled: remote === 1, sent_at: sentAt };
}

/** Reads the JSON of a batch. Single changes are checked when they are applied, so one bad one doesn't hold up the rest. */
export function readBatch(value: unknown): Batch {
  if (!isObject(value)) throw bad("the batch");
  const changes = value.changes ?? [];
  const acks = value.acks ?? [];
  if (!Array.isArray(changes) || !Array.isArray(acks)) throw bad("the batch");
  for (const ack of acks)
    if (!Array.isArray(ack) || ack.length !== 3 || typeof ack[0] !== "string" || !ID.test(ack[0]) || !["running", "succeeded", "failed"].includes(ack[1] as string) || text(ack[2], 512) === null)
      throw bad("a command's result");
  return {
    changes,
    acks: acks as [string, string, string][],
    profile: value.profile === undefined ? null : readProfile(value.profile),
    details: value.details === undefined ? null : readDetails(value.details),
    asks: readMail(value.asks, "string") as [string, string][],
    shows: readMail(value.shows, "string") as [string, string][],
    heard: readMail(value.heard, "number") as [string, number][],
    closed: readClosed(value.closed ?? []),
  };
}

function readClosed(value: unknown): string[] {
  if (!Array.isArray(value) || value.length > 64 || !value.every((view) => HEX32.test(view as string))) throw bad("the closed views");
  return value as string[];
}

function readMail(value: unknown, kind: "string" | "number"): [string, string | number][] {
  const list = value ?? [];
  if (!Array.isArray(list) || list.length > 64) throw bad("the panel messages");
  for (const item of list as unknown[]) if (!Array.isArray(item) || item.length !== 2 || !HEX32.test(item[0] as string) || typeof item[1] !== kind) throw bad("the panel messages");
  return list as [string, string | number][];
}

/** Reads the looks of `v`: [view, target, steam id, last message, sections]. */
export function readLooks(value: unknown): Look[] {
  if (!Array.isArray(value)) throw bad("v");
  return value.map((look: unknown) => {
    if (!Array.isArray(look) || look.length !== 5) throw bad("v");
    const [view, target, steam, got, sections] = look as unknown[];
    if (!HEX32.test(view as string) || !HEX32.test(target as string) || !isSteamId(steam) || integer(got, 0, Number.MAX_SAFE_INTEGER) === null || typeof sections !== "string" || !/^[a-z0-9_.,-]{0,300}$/.test(sections)) throw bad("v");
    return { view: view as string, target: target as string, steam, got: got as number, sections };
  });
}

function readProfile(value: unknown): Batch["profile"] {
  if (!isObject(value)) throw bad("the server's profile");
  const name = text(value.name, 128);
  const address = text(value.address ?? "", 128);
  const gamemode = text(value.gamemode ?? "", 128);
  const version = text(value.version ?? "", 32);
  const format = integer(value.format ?? 0, 0, 1_000_000);
  const abilities: Ability[] = [];
  if (name === null || address === null || gamemode === null || version === null || format === null || !Array.isArray(value.abilities) || value.abilities.length > 16) throw bad("the server's profile");
  for (const item of value.abilities as unknown[]) {
    if (!Array.isArray(item) || !Object.hasOwn(ACTIONS, item[0] as string) || text(item[1], 200) === null) throw bad("what the server supports");
    abilities.push({ action: item[0] as string, why: item[1] as string });
  }
  return { name, address, gamemode, abilities, version, format };
}

function readDetails(value: unknown): ServerDetails {
  if (!isObject(value)) throw bad("the server's details");
  const rows = (list: unknown, most: number, read: (row: unknown[]) => boolean): unknown[][] => {
    if (!Array.isArray(list) || list.length > most) throw bad("the server's details");
    for (const row of list as unknown[]) if (!Array.isArray(row) || !read(row)) throw bad("the server's details");
    return list as unknown[][];
  };
  const word = (v: unknown, most = 128) => text(v, most) !== null;
  return {
    modules: rows(value.modules ?? [], 256, (r) => r.length === 4 && word(r[0]) && word(r[1]) && word(r[2]) && (r[3] === 0 || r[3] === 1)) as ServerDetails["modules"],
    players: rows(value.players ?? [], 1024, (r) => r.length === 4 && isSteamId(r[0]) && word(r[1]) && integer(r[2], 0, 100_000) !== null && word(r[3])) as ServerDetails["players"],
    maps: rows(value.maps ?? [], 256, (r) => r.length === 2 && word(r[0]) && word(r[1])) as ServerDetails["maps"],
  };
}
