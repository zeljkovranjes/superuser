// Made by `npm run bundle` in services/network from worker/, src/ and adapters/. Don't edit it here.

// ../storage/cloudflare-d1/src/png.ts
var WIDTH = 256;
var BYTES_PER_ROW = WIDTH * 3;
function frame(body2) {
  const total = 4 + body2.length;
  const rows2 = Math.max(1, Math.ceil(total / BYTES_PER_ROW));
  const data = new Uint8Array(rows2 * BYTES_PER_ROW);
  new DataView(data.buffer).setUint32(0, body2.length);
  data.set(body2, 4);
  return { data, rows: rows2 };
}
var CRC_TABLE = (() => {
  const table = new Uint32Array(256);
  for (let n = 0; n < 256; n++) {
    let c = n;
    for (let k = 0; k < 8; k++) c = c & 1 ? 3988292384 ^ c >>> 1 : c >>> 1;
    table[n] = c >>> 0;
  }
  return table;
})();
function crc32(bytes) {
  let c = 4294967295;
  for (let i = 0; i < bytes.length; i++) c = CRC_TABLE[(c ^ bytes[i]) & 255] ^ c >>> 8;
  return (c ^ 4294967295) >>> 0;
}
function chunk(type, body2) {
  const out = new Uint8Array(12 + body2.length);
  const view = new DataView(out.buffer);
  view.setUint32(0, body2.length);
  for (let i = 0; i < 4; i++) out[4 + i] = type.charCodeAt(i);
  out.set(body2, 8);
  view.setUint32(8 + body2.length, crc32(out.subarray(4, 8 + body2.length)));
  return out;
}
async function deflate(bytes) {
  const stream = new Blob([bytes]).stream().pipeThrough(new CompressionStream("deflate"));
  return new Uint8Array(await new Response(stream).arrayBuffer());
}
async function encode(body2) {
  const { data, rows: rows2 } = frame(body2);
  const raw = new Uint8Array(rows2 * (1 + WIDTH * 4));
  let at = 0;
  let from = 0;
  for (let row = 0; row < rows2; row++) {
    raw[at++] = 0;
    for (let x = 0; x < WIDTH; x++) {
      raw[at++] = data[from++];
      raw[at++] = data[from++];
      raw[at++] = data[from++];
      raw[at++] = 255;
    }
  }
  const header = new Uint8Array(13);
  const view = new DataView(header.buffer);
  view.setUint32(0, WIDTH);
  view.setUint32(4, rows2);
  header[8] = 8;
  header[9] = 6;
  const parts = [
    new Uint8Array([137, 80, 78, 71, 13, 10, 26, 10]),
    chunk("IHDR", header),
    chunk("IDAT", await deflate(raw)),
    chunk("IEND", new Uint8Array(0))
  ];
  const out = new Uint8Array(parts.reduce((n, p) => n + p.length, 0));
  let offset = 0;
  for (const part of parts) {
    out.set(part, offset);
    offset += part.length;
  }
  return out;
}

// ../storage/cloudflare-d1/src/text.ts
var fatal = new TextDecoder("utf-8", { fatal: true, ignoreBOM: true });
var encoder = new TextEncoder();
function fromBase64Url(text2) {
  if (text2.length % 4 === 1) return null;
  try {
    return Uint8Array.fromBase64(text2, { alphabet: "base64url" });
  } catch {
    return null;
  }
}
function decodeText(text2) {
  const bytes = fromBase64Url(text2);
  if (bytes === null) return null;
  try {
    return fatal.decode(bytes);
  } catch {
    return null;
  }
}

// src/answers.ts
var HTTP_STATUS = {
  setup: 503,
  auth: 401,
  revoked: 401,
  clock: 400,
  bad: 400,
  denied: 403,
  missing: 404,
  conflict: 409,
  pieces: 409,
  limit: 429,
  busy: 503
};
var Refusal = class extends Error {
  code;
  constructor(code, message) {
    super(message);
    this.code = code;
  }
};
function bad(what) {
  return new Refusal("bad", `The request is malformed: ${what}.`);
}
var NOT_LINKED = "This server isn't linked, or its key is wrong. Link it again.";
var REMOVED = "The network owner removed this server from the network.";
var WRONG_SECRET = "The pairing secret is wrong.";
var STEAM_DOWN = "Steam didn't answer, so the sign-in couldn't be confirmed. Try again in a few minutes.";
var SIGN_IN_EXPIRED = "This sign-in ran out or was already used. Start again in Superuser.";

// src/pack.ts
var packPunishment = (p) => [
  p.seq,
  p.id,
  p.type,
  p.target_steam_id,
  p.target_name,
  p.reason,
  p.expires_at,
  p.actor_steam_id,
  p.actor_name,
  p.origin_server_id,
  p.target_server_id ?? "",
  p.points,
  p.revoked ? 1 : 0,
  p.revoked_by,
  p.revoke_reason,
  p.created_at,
  p.updated_at
];
var packStaff = (s) => [s.seq, s.steam_id, s.name, s.rank_id, s.scope, s.servers, s.origin_server_id, s.updated_by, s.updated_at];
var packAudit = (a) => [a.seq, a.id, a.action, a.actor_steam_id, a.actor_name, a.origin_server_id, a.target_steam_id, a.summary, a.created_at];
var CHANGES = {
  p: ["punish", ["id", "type", "steam", "name", "reason", "expires", "created", "actor", "actor_name", "rank", "points", "everywhere"]],
  r: ["revoke", ["id", "punishment", "reason", "actor", "actor_name"]],
  a: ["amend", ["id", "punishment", "reason", "expires", "actor", "actor_name"]],
  s: ["staff", ["id", "steam", "name", "rank", "scope", "servers", "actor", "actor_name"]],
  k: ["ranks", ["id", "permissions", "actor", "actor_name"]]
};
function unpackChange(change) {
  if (!Array.isArray(change)) return change;
  const shape = Object.hasOwn(CHANGES, change[0]) ? CHANGES[change[0]] : void 0;
  if (!shape || change.length !== shape[1].length + 1) return change;
  const read = { op: shape[0] };
  shape[1].forEach((name, i) => read[name] = change[i + 1]);
  if ("everywhere" in read) read.everywhere = read.everywhere === 1;
  return read;
}
var publicServer = (s) => ({
  seq: s.seq,
  server_id: s.server_id,
  name: s.name,
  address: s.address,
  status: s.status,
  gamemode: s.remote_enabled ? s.gamemode : "",
  remote_enabled: s.remote_enabled,
  abilities: s.remote_enabled ? s.abilities.map((a) => [a.action, a.why]) : [],
  version: s.version,
  format: s.format
});
var liveServer = (s, online, details) => ({
  server_id: s.server_id,
  online,
  player_count: online ? s.player_count : 0,
  max_players: s.max_players,
  last_seen_at: s.last_seen_at,
  poll_ms: s.poll_ms,
  punishment_count: s.punishment_count,
  current_map: s.remote_enabled ? s.current_map : "",
  started_at: s.remote_enabled ? s.started_at : 0,
  tickrate: s.remote_enabled ? s.tickrate : 0,
  avg_frame_ms: s.remote_enabled ? s.avg_frame_ms : 0,
  uptime_sec: s.remote_enabled && s.started_at > 0 && online ? Math.max(0, Math.round((s.last_seen_at - s.started_at) / 1e3)) : 0,
  details: details && s.remote_enabled ? s.details : null
});
var publicCommand = (c) => ({
  id: c.id,
  target: c.target_server_id,
  origin: c.origin_server_id,
  actor: c.actor_steam_id,
  actor_name: c.actor_name,
  action: c.action,
  payload: JSON.parse(c.payload_json),
  status: c.status,
  message: c.result_message,
  created_at: c.created_at,
  expires_at: c.expires_at,
  completed_at: c.completed_at
});
var publicSession = (s) => ({
  id: s.session_id,
  steam_id: s.steam_id,
  name: s.actor_name,
  origin: s.origin_server_id,
  target: s.target_server_id,
  created_at: s.created_at,
  expires_at: s.expires_at,
  last_used_at: s.last_used_at
});

// src/poll.ts
var DAY_MS = 864e5;
var DEFAULTS = {
  cf_free: { daily_budget: 8e4, base_poll_ms: 15e3 },
  cf_paid: { daily_budget: 3e5, base_poll_ms: 5e3 },
  self_hosted: { daily_budget: 0, base_poll_ms: 3e3 }
};
var LIMITS = {
  cf_free: { budget: [1e4, 95e3], base: [15e3, 3e5] },
  cf_paid: { budget: [1e5, 1e8], base: [2e3, 3e5] },
  self_hosted: { budget: [0, 0], base: [1e3, 3e5] }
};
var STEPS = [
  [0.9, 9e4],
  [0.8, 45e3]
];
var EMPTY_MS = 12e4;
var EMPTY_SELF_HOSTED_MS = 6e4;
function nextPollMs(config, used, awake) {
  let wait = config.base_poll_ms;
  if (config.host_mode !== "self_hosted") {
    wait = Math.max(wait, Math.ceil(config.active_servers * DAY_MS / config.daily_budget));
    if (config.host_mode === "cf_free") {
      for (const [share, least] of STEPS) if (used >= config.daily_budget * share) wait = Math.max(wait, least);
    }
  }
  if (awake) return wait;
  return Math.max(wait, config.host_mode === "self_hosted" ? EMPTY_SELF_HOSTED_MS : EMPTY_MS);
}
function lookEveryMs(mode) {
  return mode === "self_hosted" ? 200 : 2e3;
}
function staleMs(mode) {
  return mode === "self_hosted" ? 1e4 : 24e4;
}
function isOnline(server, mode, now) {
  return server.status === "active" && server.last_seen_at > 0 && now - server.last_seen_at <= staleMs(mode) + server.poll_ms + 25e3;
}
function worthWriting(server, live, mode, servers, now) {
  const age = now - server.last_seen_at;
  if (age >= staleMs(mode)) return true;
  if (server.viewed_until > now) return true;
  if (live.started_at !== server.started_at || live.current_map !== server.current_map) return true;
  if (live.player_count === 0 !== (server.player_count === 0)) return true;
  if (live.poll_ms > server.poll_ms + 25e3) return true;
  if (live.max_players !== server.max_players && age >= 6e4) return true;
  if (live.player_count === server.player_count) return false;
  return age >= (mode === "self_hosted" ? 5e3 : Math.max(6e4, servers * 4320));
}

// ../storage/cloudflare-d1/src/sign.ts
var encoder2 = new TextEncoder();
var cached = null;
function hmacKey(secret) {
  if (cached?.secret !== secret) {
    const key = crypto.subtle.importKey("raw", encoder2.encode(secret), { name: "HMAC", hash: "SHA-256" }, false, ["sign"]);
    cached = { secret, key };
  }
  return cached.key;
}
async function hmac(secret, text2) {
  return new Uint8Array(await crypto.subtle.sign("HMAC", await hmacKey(secret), encoder2.encode(text2)));
}
async function hmacHex(secret, text2) {
  return Array.from(await hmac(secret, text2), (b) => b.toString(16).padStart(2, "0")).join("");
}
async function verify(secret, text2, signature) {
  const mac = await hmac(secret, text2);
  let diff = 0;
  for (let i = 0; i < 32; i++) diff |= mac[i] ^ parseInt(signature.substring(i * 2, i * 2 + 2), 16);
  return diff === 0;
}

// src/token.ts
var encoder3 = new TextEncoder();
var STEAM_ID = /^[1-9]\d{0,19}$/;
var HEX32 = /^[0-9a-f]{32}$/;
var HEX64 = /^[0-9a-f]{64}$/;
function isSteamId(text2) {
  return typeof text2 === "string" && STEAM_ID.test(text2);
}
function randomId() {
  return Array.from(crypto.getRandomValues(new Uint8Array(16)), (b) => b.toString(16).padStart(2, "0")).join("");
}
async function sha256Hex(text2) {
  const hash = new Uint8Array(await crypto.subtle.digest("SHA-256", encoder3.encode(text2)));
  return Array.from(hash, (b) => b.toString(16).padStart(2, "0")).join("");
}
async function deriveToken(key, serverId, salt) {
  return `${serverId}.${await hmacHex(key, `superuser/network/server/v1
${serverId}
${salt}`)}`;
}
function secretsProblem(secrets) {
  if (!/^\d{17}$/.test(secrets.ownerSteamId)) return "OWNER_STEAM_ID is missing or isn't a 17-digit Steam ID.";
  if (secrets.pairingSecret.length < 16 || secrets.pairingSecret.length > 128) return "PAIRING_SECRET is missing or isn't 16 to 128 characters.";
  if (secrets.tokenSecret !== "" && secrets.tokenSecret.length < 32) return "TOKEN_SECRET is shorter than 32 characters. Leave it out to let the backend make its own.";
  if (secrets.tokenSecret === secrets.pairingSecret) return "TOKEN_SECRET and PAIRING_SECRET must be different.";
  return null;
}
async function sameSecret(given, expected) {
  const probe = randomId();
  return verify(expected, probe, await hmacHex(given || "-", probe));
}

// src/api.ts
var BAN_GLOBAL = "network.ban_global";
var REMOTE_VIEW = "network.remote_view";
var REMOTE_MANAGE = "network.remote_manage";
var REMOTE_RESTART = "network.remote_restart";
var PERMISSIONS = [BAN_GLOBAL, "network.manage", REMOTE_VIEW, REMOTE_MANAGE, REMOTE_RESTART];
var ACTIONS = {
  change_map: { permission: REMOTE_MANAGE, risky: true },
  toggle_module: { permission: REMOTE_MANAGE, risky: true },
  change_settings: { permission: REMOTE_MANAGE, risky: true },
  change_rank: { permission: REMOTE_MANAGE, risky: true },
  restart_server: { permission: REMOTE_RESTART, risky: true },
  kick_player: { permission: REMOTE_MANAGE, risky: false },
  broadcast_message: { permission: REMOTE_MANAGE, risky: false },
  run_command: { permission: REMOTE_MANAGE, risky: false }
};
var OWN_ACTIONS = ["change_map", "toggle_module", "restart_server"];
var OWNER_ACTIONS = ["change_staff", "change_config", "revoke_server", "revoke_punishment", "end_session"];
var isOwners = (action) => OWNER_ACTIONS.includes(action);
var WINDOWS = {
  none: { ms: null, words: "" },
  "1h": { ms: 36e5, words: " in the last hour" },
  "24h": { ms: 864e5, words: " in the last 24 hours" },
  "7d": { ms: 6048e5, words: " in the last 7 days" },
  all: { ms: Number.MAX_SAFE_INTEGER, words: "" }
};
var SIGN_IN_MS = 5 * 6e4;
var SESSION_MS = 30 * 6e4;
var SESSION_IDLE_MS = 10 * 6e4;
var SESSION_PER_MINUTE = 20;
var CONFIRM_MS = 2 * 6e4;
var COMMAND_MS = 6e4;
var AFTER_CHECK_IN_MS = 15e3;
var RESTART_MS = 5 * 6e4;
var RUN_MS = 2 * 6e4;
var MOST_HOLD_MS = 15e3;
var VIEW_MS = 6e4;
var MOST_LOOKS = 8;
var MOST_CHANGES = 500;
var MOST_ACKS = 50;
var MOST_ROWS = 500;
var PAGE_ROWS = 500;
var MOST_LOG = 100;
var MOST_HISTORY = 200;
var MOST_TIME = 253402300799e3;
var ID = /^[0-9a-f-]{1,64}$/;
var KEY = /^[a-z0-9_][a-z0-9_.-]{0,127}$/;
var MAP = /^[a-z0-9_-]{1,64}\.[a-z0-9_-]{1,64}$/;
var GONE = "This server isn't in the network any more.";
var EMPTY_PLAN = { punishments: [], staff: [], rank_permissions: null, profile: null, audit: [] };
var MODES = { cf_free: "Cloudflare Free", cf_paid: "Cloudflare Paid", self_hosted: "Self-Hosted" };
var SETTINGS = {
  host_mode: { name: "Host mode", show: (value) => MODES[value] },
  daily_budget: { name: "Requests per day", show: (value) => value === 0 ? "No limit" : value.toLocaleString("en") },
  base_poll_ms: { name: "Poll interval", show: (value) => `${value / 1e3} seconds` },
  confirm_all: { name: "Confirm every remote action", show: (value) => value ? "On" : "Off" }
};
var text = (value, most) => typeof value === "string" && value.length <= most && value.isWellFormed() && !value.includes("\0") ? value : null;
var isObject = (value) => typeof value === "object" && value !== null && !Array.isArray(value);
var integer = (value, least, most) => typeof value === "number" && Number.isSafeInteger(value) && value >= least && value <= most ? value : null;
var isActor = (value) => value === "console" || isSteamId(value);
var plural = (n, word) => `${n} ${word}${n === 1 ? "" : "s"}`;
var Api = class {
  store;
  secrets;
  now;
  sleep;
  #mode;
  #config = null;
  #configSeq = -1;
  #key = "";
  #tokens = /* @__PURE__ */ new Map();
  // Requests not yet added to the store's count, the day they belong to and when counting them began
  #counted = 0;
  #countDay = "";
  #countSince = 0;
  constructor(options) {
    this.store = options.store;
    this.secrets = options.secrets;
    this.#mode = options.mode;
    this.now = options.now ?? Date.now;
    this.sleep = options.sleep ?? ((ms) => new Promise((done) => setTimeout(done, ms)));
  }
  // ---- Who asks
  day() {
    return new Date(this.now()).toISOString().slice(0, 10);
  }
  /**
   * Signs the servers' tokens, the sign-in cookies and the pages' forms: TOKEN_SECRET, else 32 random bytes the backend made
   * on first use and keeps in its database.
   */
  async key() {
    this.#key ||= this.secrets.tokenSecret || await this.store.signingKey(randomId() + randomId());
    return this.#key;
  }
  /** The sender's row and token. The route proves the request with the token before anything else happens. */
  async caller(serverId) {
    if (!HEX32.test(serverId)) return null;
    const { server, seq, used } = await this.store.glance(serverId, this.day());
    if (!server) return null;
    const known = `${serverId}|${server.token_salt}`;
    let token = this.#tokens.get(known);
    if (token === void 0) {
      token = await deriveToken(await this.key(), serverId, server.token_salt);
      if (await sha256Hex(token) !== server.token_hash) return null;
      if (this.#tokens.size > 1e3) this.#tokens.clear();
      this.#tokens.set(known, token);
    }
    return { server, seq, used, token };
  }
  /** After the token was proven: a removed server is told so, everyone else is counted. */
  async admit(caller) {
    if (caller.server.status !== "active") throw new Refusal("revoked", REMOVED);
    const now = this.now();
    const day = this.day();
    if (this.#counted > 0 && (day !== this.#countDay || this.#counted >= 50 || now - this.#countSince >= 12e4)) {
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
  async config(seq) {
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
      seq: 0
    });
    this.#config = { ...config, owner_steam_id: this.secrets.ownerSteamId };
    this.#configSeq = seq;
    return this.#config;
  }
  async #freshConfig() {
    this.#configSeq = -1;
    return this.config(-1);
  }
  #publicConfig(config) {
    return {
      host_mode: config.host_mode,
      daily_budget: config.daily_budget,
      base_poll_ms: config.base_poll_ms,
      owner_steam_id: config.owner_steam_id,
      main_server_id: config.main_server_id,
      rank_permissions: config.rank_permissions,
      confirm_all: config.confirm_all,
      active_servers: config.active_servers,
      service: this.store.name
    };
  }
  // ---- Permissions
  /** The network permissions a player has on a server through their network rank. The network owner has all of them. */
  #permissions(steamId, serverId, config, member) {
    if (steamId === config.owner_steam_id) return PERMISSIONS;
    if (!member || member.rank_id === "" || member.scope === "scoped" && !member.servers.includes(serverId)) return [];
    return config.rank_permissions[member.rank_id] ?? [];
  }
  async #has(steamId, serverId, config, permission) {
    const member = steamId === config.owner_steam_id ? null : await this.store.staffMember(steamId);
    return this.#permissions(steamId, serverId, config, member).includes(permission);
  }
  // The server vouches for who its staff are and, without a network rank, for the rank they hold there
  #mayPunishEverywhere(actor, rank, serverId, config, member) {
    if (actor === "console" || rank === "owner") return true;
    if (this.#permissions(actor, serverId, config, member).includes(BAN_GLOBAL)) return true;
    return (config.rank_permissions[rank] ?? []).includes(BAN_GLOBAL);
  }
  // ---- Linking
  async pairStart(steam, name, address) {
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
  async pairPoll(device, serverId, prove) {
    const linked = await this.caller(serverId);
    if (linked) {
      if (!await prove(linked.token)) throw new Refusal("auth", SIGN_IN_EXPIRED);
      return linked.server.status === "active";
    }
    const signIn = await this.store.signIn(device, this.now());
    if (!signIn || signIn.purpose !== "pair") throw new Refusal("auth", SIGN_IN_EXPIRED);
    const detail = JSON.parse(signIn.detail);
    if (detail.server_id !== serverId || !await prove(await deriveToken(await this.key(), serverId, detail.salt))) throw new Refusal("auth", SIGN_IN_EXPIRED);
    return false;
  }
  /** After Steam confirmed the owner: the server joins. */
  async finishPairing(device, detail, steam) {
    const { server_id, salt, name, address } = JSON.parse(detail);
    const now = this.now();
    await this.#freshConfig();
    const token_hash = await sha256Hex(await deriveToken(await this.key(), server_id, salt));
    const audit = this.#entry(`${server_id}-1`, "link", steam, "", server_id, "", `Linked ${name}.`, now);
    return this.store.finishPairing(device, { server_id, token_hash, token_salt: salt, name, address }, audit, now);
  }
  #entry(id, action, actor, actorName, origin, target, summary, now) {
    return { id, action, actor_steam_id: actor, actor_name: actorName, origin_server_id: origin, target_steam_id: target, summary, created_at: now };
  }
  /** The server takes itself out of the network. */
  async leave(caller) {
    const now = this.now();
    const { server_id, name } = caller.server;
    await this.store.revokeServer(server_id, null, this.#entry(`${server_id}-2`, "unlink", "console", "", server_id, "", `${name} left the network.`, now), now);
    return {};
  }
  // ---- Sync
  async sync(caller, request) {
    const { server } = caller;
    const started = this.now();
    let config = await this.config(caller.seq);
    let seq = caller.seq;
    let refused = [];
    const players = request.beat ? request.beat.live.player_count : server.player_count;
    const awake = players > 0 || server.viewed_until > started;
    const live = request.beat ? { ...request.beat.live, poll_ms: nextPollMs(config, caller.used, awake) } : null;
    const fresh = request.beat !== null && request.beat.sent_at > server.beat_at;
    let changed = false;
    if (request.batch || fresh && request.beat.remote_enabled !== server.remote_enabled) {
      const remote = fresh ? request.beat.remote_enabled : server.remote_enabled;
      refused = await this.#applyBatch(server, request.batch, remote, live, config, started);
      changed = true;
    }
    if (live && fresh && (worthWriting(server, live, config.host_mode, config.active_servers, started) || (request.batch?.details ?? null) !== null)) {
      const details = !request.beat.remote_enabled ? null : request.batch?.details ?? void 0;
      await this.store.touch(server.server_id, live, details, request.beat.sent_at, started);
    }
    let inbox = server.inbox;
    const looks = /* @__PURE__ */ new Map();
    if (request.looks.length > MOST_LOOKS) throw bad("too many looks");
    for (const look of request.looks) looks.set(look, await this.#look(server.server_id, look, config, started));
    const gone = request.batch ? await this.#carryMail(server.server_id, request.batch, started) : [];
    const watch = request.looks[0]?.target ?? "";
    if (changed || request.looks.length > 0) {
      const pulse = await this.store.pulse(server.server_id, "");
      seq = pulse.seq;
      inbox = pulse.inbox;
    }
    const quiet = () => request.cursor === seq && (request.inbox === null || request.inbox === inbox);
    const until = started + Math.min(request.hold, MOST_HOLD_MS);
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
    const answer2 = { now, next_poll_ms: nextPollMs(config, caller.used, awake), used: caller.used };
    if (request.cursor > seq) return { ...answer2, cursor: request.cursor, more: false, reset: true };
    if (request.batch) answer2.refused = refused;
    if (gone.length > 0) answer2.gone = gone;
    if (request.cursor < seq) {
      const changes = await this.store.changes(request.cursor, MOST_ROWS);
      answer2.cursor = changes.cursor;
      answer2.more = changes.more;
      answer2.punishments = changes.punishments;
      answer2.staff = changes.staff;
      answer2.servers = changes.servers.map(publicServer);
      answer2.audit = changes.audit;
      if (config.seq > request.cursor) answer2.config = this.#publicConfig(config);
    } else {
      answer2.cursor = seq;
      answer2.more = false;
    }
    if (request.inbox !== null && request.inbox !== inbox) answer2.inbox = await this.#inbox(server, live?.started_at ?? server.started_at, now);
    if (request.list !== "") Object.assign(answer2, await this.#list(request.list, config, now));
    if (looks.size > 0) answer2.looks = await Promise.all([...looks].map(([look, why]) => this.#show(server.server_id, look, why, config, now)));
    return answer2;
  }
  /** Keeps a window on another server open. Answers why not, or "". */
  async #look(origin, look, config, now) {
    if (!await this.#has(look.steam, look.target, config, REMOTE_VIEW)) return "Your network rank can't look at this server.";
    const target = await this.store.server(look.target);
    if (!target || target.status !== "active") return "This server isn't in the network any more.";
    if (!target.remote_enabled) return `Remote management is off on ${target.name}.`;
    const view = { view_id: look.view, origin_server_id: origin, target_server_id: look.target, steam_id: look.steam, sections: look.sections, until: now + VIEW_MS };
    await this.store.look(view, now + VIEW_MS / 2, now);
    return "";
  }
  async #show(origin, look, why, config, now) {
    if (why !== "") return { view: look.view, refused: why };
    const target = await this.store.server(look.target);
    if (!target) return { view: look.view, refused: "This server isn't in the network any more." };
    const mail = await this.store.collect(look.view, "viewer", origin, look.got);
    return { view: look.view, live: liveServer(target, isOnline(target, config.host_mode, now), true), mail: mail.map((m) => [m.number, m.body]) };
  }
  /** Answers the views nobody looks through any more, so their target stops sending. */
  async #carryMail(here, batch, now) {
    const gone = [];
    for (const view of batch.closed) await this.store.closeView(view, here);
    for (const [view, got] of batch.heard) await this.store.collect(view, "target", here, got);
    for (const [to, list] of [["target", batch.asks], ["viewer", batch.shows]]) {
      const byView = Map.groupBy(list, ([view]) => view);
      for (const [view, messages] of byView)
        if (!await this.store.post(view, here, to, JSON.stringify(messages.map(([, body2]) => body2)), now) && to === "viewer") gone.push(view);
    }
    return gone;
  }
  async #inbox(server, boot, now) {
    await this.store.expireCommands(now, "The server didn't answer in time.");
    const current = (await this.store.glance(server.server_id, this.day())).server ?? server;
    const inbox = await this.store.inbox(server.server_id, now);
    const run = [];
    for (const command of inbox.run) {
      if (isOwners(command.action)) continue;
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
      views: inbox.views.map((v) => ({ view: v.view_id, steam: v.steam_id, sections: v.sections, mail: inbox.mail.filter((m) => m.view_id === v.view_id).map((m) => [m.number, m.body]) }))
    };
  }
  async #list(viewer, config, now) {
    const servers = await this.store.servers();
    const answer2 = { live: servers.filter((s) => s.status === "active").map((s) => liveServer(s, isOnline(s, config.host_mode, now), false)) };
    if (viewer === config.owner_steam_id) {
      answer2.sessions = (await this.store.sessions(now)).map(publicSession);
      answer2.commands = (await this.store.openCommands()).map((c) => ({ ...publicCommand(c), payload: {}, text: describe(c) }));
    }
    return answer2;
  }
  // ---- Changes
  async #applyBatch(server, batch, remote, live, config, now) {
    const changes = batch?.changes ?? [];
    const acks = batch?.acks ?? [];
    if (changes.length > MOST_CHANGES || acks.length > MOST_ACKS) throw bad("too many changes in one batch");
    const refused = [];
    const plan = { punishments: [], staff: [], rank_permissions: null, profile: null, audit: [] };
    const read = [];
    for (const change of changes) {
      if (!isObject(change) || typeof change.id !== "string" || !ID.test(change.id)) throw bad("a change without a proper id");
      read.push(change);
    }
    const ids = read.map((change) => change.id);
    const done = new Set(ids.length ? await this.store.applied(ids) : []);
    const named = read.flatMap((c) => c.op === "punish" ? [c.id] : typeof c.punishment === "string" ? [c.punishment] : []);
    const known = /* @__PURE__ */ new Map();
    for (const punishment of named.length ? await this.store.punishments([...new Set(named)]) : []) known.set(punishment.id, punishment);
    const actors = read.filter((c) => c.op === "punish" && c.everywhere === true && isSteamId(c.actor)).map((c) => c.actor);
    const members = /* @__PURE__ */ new Map();
    for (const member of actors.length ? await this.store.staff([...new Set(actors)]) : []) members.set(member.steam_id, member);
    const touched = /* @__PURE__ */ new Map();
    const staffed = /* @__PURE__ */ new Map();
    for (const change of read) {
      const id = change.id;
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
    const profile = {
      name: batch?.profile?.name || server.name,
      address: batch?.profile?.address ?? server.address,
      gamemode: batch?.profile?.gamemode ?? server.gamemode,
      remote_enabled: remote,
      abilities: batch?.profile?.abilities ?? server.abilities,
      version: batch?.profile?.version ?? server.version,
      format: batch?.profile?.format ?? server.format
    };
    const { name, address, gamemode, remote_enabled, abilities, version, format } = server;
    if (JSON.stringify(profile) !== JSON.stringify({ name, address, gamemode, remote_enabled, abilities, version, format })) plan.profile = profile;
    const results = [];
    for (const [id, status, message] of acks) {
      const command = await this.store.command(id);
      if (!command || command.target_server_id !== server.server_id || isOwners(command.action)) continue;
      results.push({ command, status, message });
    }
    if (plan.punishments.length || plan.staff.length || plan.rank_permissions || plan.profile || plan.audit.length) {
      if (!await this.store.apply(server.server_id, plan, now)) throw new Refusal("revoked", REMOVED);
    }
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
  async #dropSessionsWithoutPermission(now) {
    const open = await this.store.sessions(now);
    if (open.length === 0) return;
    const config = await this.#freshConfig();
    for (const session of open) {
      const allowed = await this.#has(session.steam_id, session.target_server_id, config, REMOTE_MANAGE) || await this.#has(session.steam_id, session.target_server_id, config, REMOTE_RESTART);
      if (!allowed) await this.store.endSessions({ session_id: session.session_id }, "Your rank no longer allows it.", now);
    }
  }
  #change(change, id, server, config, known, members, touched, staffed, plan, now) {
    const actor = change.actor;
    const actorName = text(change.actor_name ?? "", 128);
    if (!isActor(actor) || actorName === null) throw bad("who made the change");
    const log = (action, target, summary) => plan.audit.push(this.#entry(id, action, actor, actorName, server.server_id, target, summary, now));
    if (change.op === "punish") {
      const type = change.type;
      const name2 = text(change.name ?? "", 128);
      const reason = text(change.reason, 256);
      const expires = integer(change.expires, 0, MOST_TIME);
      const created = integer(change.created, 1, MOST_TIME);
      const points = integer(change.points ?? 0, 0, 10);
      if (type !== "ban" && type !== "gag" && type !== "warn") throw bad("the punishment's type");
      if (!isSteamId(change.steam) || name2 === null || !reason || expires === null || created === null || points === null) throw bad("a punishment");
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
      const punishment = {
        id,
        type,
        target_steam_id: change.steam,
        target_name: name2,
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
        updated_at: now
      };
      known.set(id, punishment);
      touched.set(id, punishment);
      log(type, change.steam, `${everywhere ? "Whole network" : "This server"}: ${reason}`);
      return;
    }
    if (change.op === "revoke" || change.op === "amend") {
      const old = typeof change.punishment === "string" ? known.get(change.punishment) : void 0;
      const reason = text(change.reason, 256);
      if (!old) throw new Refusal("missing", "The network has no such punishment.");
      if (!reason) throw bad("the reason");
      if (old.origin_server_id !== server.server_id) throw new Refusal("denied", "Only the server that made a punishment, or the network owner, can change it for everyone.");
      if (old.revoked) return;
      let next;
      if (change.op === "revoke") next = { ...old, revoked: true, revoked_by: actor, revoke_reason: reason, updated_at: now };
      else {
        const expires = integer(change.expires, 0, MOST_TIME);
        if (expires === null || old.type === "warn" && expires !== 0) throw bad("the new end");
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
      const permissions = {};
      for (const [rank2, held] of Object.entries(change.permissions)) {
        if (!KEY.test(rank2) || !Array.isArray(held)) throw bad("the rank permissions");
        const kept = PERMISSIONS.filter((permission) => held.includes(permission));
        if (kept.length) permissions[rank2] = kept;
      }
      plan.rank_permissions = permissions;
      log("ranks", "", "Changed which ranks hold network permissions.");
      return;
    }
    const rank = text(change.rank, 64);
    const name = text(change.name ?? "", 128);
    const servers = change.servers ?? [];
    if (!isSteamId(change.steam) || name === null || rank === null || rank !== "" && !KEY.test(rank) || rank === "owner" || rank === "player") throw bad("the staff member or rank");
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
      servers: scoped ? [...new Set(servers)] : [],
      origin_server_id: server.server_id,
      updated_by: actor,
      updated_at: now
    });
    log(rank === "" ? "unstaff" : "staff", change.steam, rank === "" ? "Removed from every server." : `${rank} on ${scoped ? plural(new Set(servers).size, "server") : "all servers"}.`);
  }
  // ---- Loading everything
  async load(caller, from, to) {
    const now = this.now();
    if (to > 0) return { punishments: await this.store.loadPage(from, to, now) };
    const plan = await this.store.loadPlan(now, PAGE_ROWS);
    const [staff, servers, audit, config] = await Promise.all([this.store.loadStaff(), this.store.servers(), this.store.loadAudit(MOST_LOG), this.config(caller.seq)]);
    return { ...plan, staff, servers: servers.map(publicServer), audit, config: this.#publicConfig(config) };
  }
  async history(steam) {
    if (!isSteamId(steam)) throw bad("the Steam ID");
    return { steam_id: steam, punishments: await this.store.history(steam, MOST_HISTORY) };
  }
  async serverList(caller) {
    const now = this.now();
    const config = await this.config(caller.seq);
    const servers = await this.store.servers();
    return { servers: servers.map((s) => ({ ...publicServer(s), ...liveServer(s, isOnline(s, config.host_mode, now), false) })) };
  }
  // ---- What only the network owner does. Asked for by any server, proven on the confirmation page, done here
  /** The request checked against the network as it is now, with the names that the page and the log show. */
  async #ownerPayload(action, p, here, config, now) {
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
        const session = await this.store.session(p.session);
        if (!session || session.ended !== "" || session.expires_at <= now) throw new Refusal("missing", "There is no such remote session.");
        return { ...p, steam: session.steam_id, name: session.actor_name };
      }
    }
  }
  /** What the page lists: everything the owner needs to know before Confirm, as it is now. */
  async #ownerDetails(command, config) {
    const p = JSON.parse(command.payload_json);
    const server = async (id) => {
      const found = id === "" ? null : await this.store.server(id);
      return found ? `${found.name} (${id.slice(0, 8)})` : "(none)";
    };
    switch (command.action) {
      case "change_config": {
        const change = await this.#configChange(p, config);
        const lines = [];
        for (const key of Object.keys(change)) {
          if (key === "main_server_id") lines.push(["Main server", `${await server(config.main_server_id)}  \u2192  ${await server(change.main_server_id)}`]);
          else lines.push([SETTINGS[key].name, `${SETTINGS[key].show(config[key])}  \u2192  ${SETTINGS[key].show(change[key])}`]);
        }
        return lines;
      }
      case "revoke_server": {
        const id = p.server;
        const since = this.#since(command);
        const undone = since === null ? 0 : await this.store.undoable(id, since);
        const lines = [["Server", await server(id)], ["Punishments it undoes", since === null ? "None, they all stay" : `${undone}, on every server`]];
        if (config.main_server_id === id) lines.push(["Main server", "Yes. Choose another one afterwards"]);
        return lines;
      }
      case "revoke_punishment": {
        const old = await this.#punishment(p.punishment);
        return [["Player", `${old.target_name} (${old.target_steam_id})`.trim()], ["Given for", old.reason], ["Given on", `${await server(old.origin_server_id)}, by ${old.actor_name || old.actor_steam_id}`], ["Why undo it", p.reason]];
      }
      case "end_session": {
        const session = await this.store.session(p.session);
        return session ? [["Of", `${session.actor_name} (${session.steam_id})`], ["From", await server(session.origin_server_id)], ["To", await server(session.target_server_id)]] : [];
      }
      case "change_staff": {
        const servers = p.scope === "scoped" ? p.servers : [];
        return servers.length ? [["Servers", (await Promise.all(servers.map(server))).join(", ")]] : [];
      }
      default:
        return [];
    }
  }
  /** Does it, once, after the owner pressed Confirm. */
  async #runOwner(command, here, config, now) {
    if (!await this.store.advance(command.id, ["waiting"], "running", "", now + RUN_MS, 0, now)) return false;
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
  async #own(command, here, config, now) {
    const p = JSON.parse(command.payload_json);
    const { actor_steam_id: owner, actor_name: name } = command;
    const entry = (action, player, summary) => this.#entry(`${command.id}-2`, action, owner, name, here.server_id, player, summary, now);
    switch (command.action) {
      case "change_config": {
        const change = await this.#configChange(p, config);
        if (Object.keys(change).length === 0) return "Nothing was left to change.";
        await this.store.configure(change, entry("config", "", `Changed ${Object.keys(change).join(", ")}.`));
        this.#configSeq = -1;
        return "Saved for the whole network.";
      }
      case "revoke_server": {
        const undone = await this.store.revokeServer(p.server, this.#since(command), entry("revoke_server", "", describe(command)), now);
        if (undone === false) throw new Refusal("missing", GONE);
        return `${p.name} was removed from the network.${undone > 0 ? ` ${plural(undone, "punishment")} of it ${undone === 1 ? "was" : "were"} undone.` : ""}`;
      }
      case "revoke_punishment": {
        const old = await this.#punishment(p.punishment);
        if (old.revoked) return "It was lifted already.";
        const punishments = [{ ...old, revoked: true, revoked_by: owner, revoke_reason: p.reason, updated_at: now }];
        await this.#write(here, { ...EMPTY_PLAN, punishments, audit: [entry(`un${old.type}`, old.target_steam_id, p.reason)] }, now);
        return "Undone on every server.";
      }
      case "end_session":
        await this.store.endSessions({ session_id: p.session }, "The network owner ended it.", now);
        await this.#log(here.server_id, entry("end_session", p.steam, describe(command)), now);
        return "The remote session ended.";
      default:
        await this.#write(here, this.#staffPlan(p, `${command.id}-2`, owner, name, here, config, now), now);
        await this.#dropSessionsWithoutPermission(now);
        return "Changed.";
    }
  }
  async #write(here, plan, now) {
    if (!await this.store.apply(here.server_id, plan, now)) throw new Refusal("revoked", REMOVED);
  }
  async #punishment(id) {
    const [found] = await this.store.punishments([id]);
    if (!found) throw new Refusal("missing", "The network has no such punishment.");
    return found;
  }
  /** From when on removing the server undoes its punishments, counted from when it was asked. null: it undoes none. */
  #since(command) {
    const { window } = JSON.parse(command.payload_json);
    const { ms } = WINDOWS[window];
    return ms === null ? null : Math.max(0, command.created_at - ms);
  }
  // The owner proves who they are on the page, so this counts wherever it is asked for
  #staffPlan(p, id, actor, name, here, config, now) {
    const plan = { ...EMPTY_PLAN, audit: [] };
    const staffed = /* @__PURE__ */ new Map();
    this.#change({ ...p, op: "staff", actor: actor || config.owner_steam_id, actor_name: name }, id, here, { ...config, main_server_id: here.server_id }, /* @__PURE__ */ new Map(), /* @__PURE__ */ new Map(), /* @__PURE__ */ new Map(), staffed, plan, now);
    plan.staff = [...staffed.values()];
    return plan;
  }
  /** What the asked settings would change, checked. A new host mode brings its own budget and interval. */
  async #configChange(p, config) {
    const change = {};
    const mode = p.host_mode ?? config.host_mode;
    if (!Object.hasOwn(DEFAULTS, mode)) throw bad("the host mode");
    if (mode !== config.host_mode) Object.assign(change, { host_mode: mode, ...DEFAULTS[mode] });
    const { budget, base } = LIMITS[mode];
    if (p.daily_budget !== void 0 && mode !== "self_hosted") {
      const value = integer(p.daily_budget, budget[0], budget[1]);
      if (value === null) throw new Refusal("bad", `The daily budget is ${budget[0].toLocaleString("en")} to ${budget[1].toLocaleString("en")} requests.`);
      change.daily_budget = value;
    }
    if (p.base_poll_ms !== void 0) {
      const value = integer(p.base_poll_ms, base[0], base[1]);
      if (value === null) throw new Refusal("bad", `The poll interval is ${base[0] / 1e3} to ${base[1] / 1e3} seconds.`);
      change.base_poll_ms = value;
    }
    if (p.main_server_id !== void 0) {
      const main = typeof p.main_server_id === "string" && HEX32.test(p.main_server_id) ? await this.store.server(p.main_server_id) : null;
      if (!main || main.status !== "active") throw new Refusal("missing", "The main server must be a linked server.");
      change.main_server_id = main.server_id;
    }
    if (p.confirm_all !== void 0) {
      if (typeof p.confirm_all !== "boolean") throw bad("confirm_all");
      change.confirm_all = p.confirm_all;
    }
    return Object.fromEntries(Object.entries(change).filter(([key, value]) => config[key] !== value));
  }
  // ---- Remote management
  async #target(id) {
    const target = typeof id === "string" && HEX32.test(id) ? await this.store.server(id) : null;
    if (!target || target.status !== "active") throw new Refusal("missing", GONE);
    return target;
  }
  /** Starts the Steam sign-in that opens a remote session from this server to `to`. */
  async openSession(caller, to, steam, name) {
    if (!isSteamId(steam) || text(name, 128) === null) throw bad("the staff member");
    const now = this.now();
    const target = await this.#target(to);
    if (target.server_id === caller.server.server_id) throw new Refusal("conflict", "You are on this server. Its own actions need no remote session.");
    if (!target.remote_enabled) throw new Refusal("conflict", `Remote management is off on ${target.name}.`);
    const config = await this.config(caller.seq);
    if (!await this.#has(steam, to, config, REMOTE_MANAGE) && !await this.#has(steam, to, config, REMOTE_RESTART))
      throw new Refusal("denied", `Your network rank can't manage ${target.name}.`);
    const device = randomId();
    const detail = JSON.stringify({ origin: caller.server.server_id, origin_name: caller.server.name, target: to, target_name: target.name, name });
    await this.store.addSignIn({ device, purpose: "remote", steam_id: steam, detail, response_nonce: "", expires_at: now + SIGN_IN_MS }, now);
    return { device };
  }
  async finishSession(device, detail, steam) {
    const { origin, target, target_name, name } = JSON.parse(detail);
    const now = this.now();
    const session = {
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
      ended: ""
    };
    return this.store.finishSession(device, session, this.#entry(`${session.session_id}-1`, "remote_session", steam, name, origin, "", `Opened a remote session to ${target_name}.`, now), now);
  }
  async queue(caller, body2) {
    const now = this.now();
    const here = caller.server;
    const action = body2.action;
    if (typeof body2.id !== "string" || !ID.test(body2.id)) throw bad("the command's id");
    if (!Object.hasOwn(ACTIONS, action) && !isOwners(action)) throw bad("the action");
    let payload = readPayload(action, body2.payload);
    const config = await this.config(caller.seq);
    const command = {
      id: body2.id,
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
      boot: 0
    };
    if (body2.session === void 0 || body2.session === "") {
      if (!isOwners(action) && !OWN_ACTIONS.includes(action)) throw new Refusal("denied", "Actions on another server need a remote session. Sign in with Steam first.");
      const name = text(body2.name ?? "", 128);
      if (!isSteamId(body2.steam) || name === null) throw bad("the staff member");
      if (isOwners(action)) {
        if (body2.steam !== config.owner_steam_id) throw new Refusal("denied", "Only the network owner can do this, and that is another Steam account.");
        payload = await this.#ownerPayload(action, payload, here, config, now);
        command.payload_json = JSON.stringify(payload);
      }
      command.actor_steam_id = body2.steam;
      command.actor_name = name;
    } else {
      const session = typeof body2.session === "string" && HEX32.test(body2.session) ? await this.store.session(body2.session) : null;
      if (!session || session.origin_server_id !== here.server_id) throw new Refusal("denied", "There is no such remote session. Sign in with Steam first.");
      if (session.ended !== "" || session.expires_at <= now || session.last_used_at + SESSION_IDLE_MS <= now)
        throw new Refusal("denied", "The remote session ended. Sign in with Steam again.");
      if (isOwners(action)) throw bad("the action");
      const rule = ACTIONS[action];
      if (body2.target !== void 0 && body2.target !== session.target_server_id) throw new Refusal("denied", "This remote session is for another server.");
      const target = await this.#target(session.target_server_id);
      if (!target.remote_enabled) throw new Refusal("conflict", `Remote management is off on ${target.name}.`);
      if (!await this.#has(session.steam_id, target.server_id, config, rule.permission)) throw new Refusal("denied", `Your network rank can't do this on ${target.name}.`);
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
  async #log(serverId, entry, now) {
    await this.store.apply(serverId, { ...EMPTY_PLAN, audit: [entry] }, now);
  }
  /** Until when a queued command may start: 60 seconds, or a little after the next check-in of a server that is online but asks rarely. */
  #runBy(target, config, now) {
    return now + (isOnline(target, config.host_mode, now) ? Math.max(COMMAND_MS, target.poll_ms + AFTER_CHECK_IN_MS) : COMMAND_MS);
  }
  async #finish(command, status, message, now) {
    if (!await this.store.advance(command.id, ["queued", "running"], status, message, 0, 0, now)) return;
    const result = `${describe(command)} ${status === "succeeded" ? "Done" : "Failed"}${message ? `: ${message}` : "."}`;
    await this.#log(command.target_server_id, this.#entry(`${command.id}-2`, command.action, command.actor_steam_id, command.actor_name, command.origin_server_id, payloadPlayer(command), result, now), now);
  }
  /** What the confirmation page shows. Null once there is nothing to confirm. */
  async confirmation(id) {
    const command = ID.test(id) ? await this.store.command(id) : null;
    if (!command || command.status !== "waiting" || command.expires_at <= this.now()) return null;
    const [target, origin] = await Promise.all([this.store.server(command.target_server_id), this.store.server(command.origin_server_id)]);
    if (!target || !origin || target.status !== "active" || origin.status !== "active") return null;
    if (isOwners(command.action)) return { command, what: describe(command), details: await this.#ownerDetails(command, await this.#freshConfig()), target: "The whole network", origin: origin.name, local: false };
    return { command, what: describe(command), details: detailsOf(command), target: target.name, origin: origin.name, local: target.server_id === origin.server_id };
  }
  /** The person who gave the command pressed Confirm. Everything is checked again: time has passed. */
  async confirm(id, steam) {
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
      if (!target.remote_enabled || !await this.#has(steam, target.server_id, config, ACTIONS[command.action].permission)) return false;
    }
    return this.store.confirm(id, this.#runBy(target, config, now), now);
  }
  async cancel(caller, id) {
    const command = ID.test(id) ? await this.store.command(id) : null;
    const here = caller.server.server_id;
    if (!command || command.origin_server_id !== here && command.target_server_id !== here) throw new Refusal("missing", "There is no such command.");
    if (!await this.store.advance(id, ["waiting", "queued"], "cancelled", "Cancelled.", 0, 0, this.now())) throw new Refusal("conflict", "It is too late to cancel this.");
    return {};
  }
  /** The server a session started on or acts on can end it. The network owner ends any other with "end_session". */
  async endSession(caller, id) {
    const session = HEX32.test(id) ? await this.store.session(id) : null;
    const here = caller.server.server_id;
    if (!session || session.origin_server_id !== here && session.target_server_id !== here)
      throw new Refusal("missing", "There is no such remote session.");
    await this.store.endSessions({ session_id: id }, "Ended.", this.now());
    return {};
  }
};
var MOST_SETTINGS = 50;
var HOW = /^(reset|add|remove|(rank|reset):[a-z0-9_.-]{1,64})?$/;
var RANK_COMMANDS = ["rank", "group", "user"];
var isLine = (value, most) => text(value, most) !== null && value.trim() !== "" && !/[\r\n]/.test(value);
function readPayload(action, payload) {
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
      for (const change of changes)
        if (!Array.isArray(change) || change.length < 3 || change.length > 4 || typeof change[0] !== "string" || !KEY.test(change[0]) || text(change[1], 8e3) === null || text(change[2], 8e3) === null || change.length === 4 && !HOW.test(change[3])) throw bad("the settings");
      return { changes };
    }
    case "change_rank":
      if (!RANK_COMMANDS.includes(from.command) || !Array.isArray(from.arguments) || from.arguments.length < 1 || from.arguments.length > 8 || !from.arguments.every((a) => isLine(a, 256))) throw bad("the rank change");
      return { command: from.command, arguments: from.arguments };
    case "change_staff":
      return { steam: from.steam, name: from.name, rank: from.rank, scope: from.scope, servers: from.servers };
    case "change_config":
      return { host_mode: from.host_mode, daily_budget: from.daily_budget, base_poll_ms: from.base_poll_ms, main_server_id: from.main_server_id, confirm_all: from.confirm_all };
    case "revoke_server":
      if (!HEX32.test(from.server) || typeof from.window !== "string" || !Object.hasOwn(WINDOWS, from.window)) throw bad("the server or the window");
      return { server: from.server, window: from.window };
    case "revoke_punishment":
      if (typeof from.punishment !== "string" || !ID.test(from.punishment) || !isLine(from.reason ?? "Undone by the network owner.", 256)) throw bad("the punishment or reason");
      return { punishment: from.punishment, reason: from.reason ?? "Undone by the network owner." };
    case "end_session":
      if (!HEX32.test(from.session)) throw bad("the remote session");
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
var payloadPlayer = (command) => {
  const { steam } = JSON.parse(command.payload_json);
  return steam ?? "";
};
function describe(command) {
  const p = JSON.parse(command.payload_json);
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
function detailsOf(command) {
  if (command.action !== "change_settings") return [];
  const short = (value) => value === "" ? "(empty)" : value.length > 200 ? `${value.slice(0, 200)}\u2026 (${value.length} characters)` : value;
  const { changes } = JSON.parse(command.payload_json);
  return changes.map(([key, from, to, how = ""]) => {
    const [what, rank] = how.split(":");
    if (how === "add" || how === "remove") return [key, `${how === "add" ? "Add" : "Remove"} ${short(to)}`];
    return [rank ? `${key} for ${rank}` : key, `${short(from)}  \u2192  ${what === "reset" ? rank ? "(the server's value)" : "(the default)" : short(to)}`];
  });
}
function readBeat(value, sentAt) {
  if (!Array.isArray(value) || value.length !== 7) throw bad("b");
  const [players, most, started, remote, tick, frame2, map] = value;
  const n = (v, top) => typeof v === "number" && Number.isFinite(v) && v >= 0 && v <= top ? v : null;
  const live = { player_count: n(players, 1024), max_players: n(most, 1024), started_at: n(started, MOST_TIME), tickrate: n(tick, 1e4), avg_frame_ms: n(frame2, 1e5), current_map: text(map, 128) };
  if (Object.values(live).some((v) => v === null) || remote !== 0 && remote !== 1) throw bad("b");
  return { live, remote_enabled: remote === 1, sent_at: sentAt };
}
function readBatch(value) {
  if (!isObject(value)) throw bad("the batch");
  const changes = value.changes ?? [];
  const acks = value.acks ?? [];
  if (!Array.isArray(changes) || !Array.isArray(acks)) throw bad("the batch");
  for (const ack of acks)
    if (!Array.isArray(ack) || ack.length !== 3 || typeof ack[0] !== "string" || !ID.test(ack[0]) || !["running", "succeeded", "failed"].includes(ack[1]) || text(ack[2], 512) === null)
      throw bad("a command's result");
  return {
    changes,
    acks,
    profile: value.profile === void 0 ? null : readProfile(value.profile),
    details: value.details === void 0 ? null : readDetails(value.details),
    asks: readMail(value.asks, "string"),
    shows: readMail(value.shows, "string"),
    heard: readMail(value.heard, "number"),
    closed: readClosed(value.closed ?? [])
  };
}
function readClosed(value) {
  if (!Array.isArray(value) || value.length > 64 || !value.every((view) => HEX32.test(view))) throw bad("the closed views");
  return value;
}
function readMail(value, kind) {
  const list = value ?? [];
  if (!Array.isArray(list) || list.length > 64) throw bad("the panel messages");
  for (const item of list) if (!Array.isArray(item) || item.length !== 2 || !HEX32.test(item[0]) || typeof item[1] !== kind) throw bad("the panel messages");
  return list;
}
function readLooks(value) {
  if (!Array.isArray(value)) throw bad("v");
  return value.map((look) => {
    if (!Array.isArray(look) || look.length !== 5) throw bad("v");
    const [view, target, steam, got, sections] = look;
    if (!HEX32.test(view) || !HEX32.test(target) || !isSteamId(steam) || integer(got, 0, Number.MAX_SAFE_INTEGER) === null || typeof sections !== "string" || !/^[a-z0-9_.,-]{0,300}$/.test(sections)) throw bad("v");
    return { view, target, steam, got, sections };
  });
}
function readProfile(value) {
  if (!isObject(value)) throw bad("the server's profile");
  const name = text(value.name, 128);
  const address = text(value.address ?? "", 128);
  const gamemode = text(value.gamemode ?? "", 128);
  const version = text(value.version ?? "", 32);
  const format = integer(value.format ?? 0, 0, 1e6);
  const abilities = [];
  if (name === null || address === null || gamemode === null || version === null || format === null || !Array.isArray(value.abilities) || value.abilities.length > 16) throw bad("the server's profile");
  for (const item of value.abilities) {
    if (!Array.isArray(item) || !Object.hasOwn(ACTIONS, item[0]) || text(item[1], 200) === null) throw bad("what the server supports");
    abilities.push({ action: item[0], why: item[1] });
  }
  return { name, address, gamemode, abilities, version, format };
}
function readDetails(value) {
  if (!isObject(value)) throw bad("the server's details");
  const rows2 = (list, most, read) => {
    if (!Array.isArray(list) || list.length > most) throw bad("the server's details");
    for (const row of list) if (!Array.isArray(row) || !read(row)) throw bad("the server's details");
    return list;
  };
  const word = (v, most = 128) => text(v, most) !== null;
  return {
    modules: rows2(value.modules ?? [], 256, (r) => r.length === 4 && word(r[0]) && word(r[1]) && word(r[2]) && (r[3] === 0 || r[3] === 1)),
    players: rows2(value.players ?? [], 1024, (r) => r.length === 4 && isSteamId(r[0]) && word(r[1]) && integer(r[2], 0, 1e5) !== null && word(r[3])),
    maps: rows2(value.maps ?? [], 256, (r) => r.length === 2 && word(r[0]) && word(r[1]))
  };
}

// src/page.ts
function escape(text2) {
  return text2.replace(/[&<>"']/g, (c) => `&#${c.charCodeAt(0)};`);
}
var style = `
:root{color-scheme:dark;--text:#f0f1f3;--muted:#a9adb6;--line:rgb(255 255 255 / 8%);--accent:#60ff80;--danger:#ff6e60}
*{box-sizing:border-box}
body{margin:0;padding:16px;min-height:100vh;display:grid;place-items:center;color:var(--text);font:14px/1.5 "Segoe UI",system-ui,sans-serif;background:#0c0d10}
main{width:min(100%,460px);background:#14161a;border:1px solid rgb(255 255 255 / 12%);border-radius:8px;overflow-wrap:anywhere}
header{padding:12px 24px;border-bottom:1px solid var(--line);font:700 13px/1.4 ui-monospace,Consolas,monospace;letter-spacing:.2em}
section{padding:24px}
h1{margin:0;font-size:18px;line-height:1.4}
p{margin:6px 0 0;color:var(--muted)}
.code{margin:20px 0 12px;background:rgb(0 0 0 / 25%);border:1px solid var(--line);border-radius:6px;text-align:center;padding:16px 0;font:600 34px/1.25 ui-monospace,Consolas,monospace;letter-spacing:.3em;text-indent:.3em}
dl{margin:16px 0 0;font-size:13px}
dl>div{display:flex;justify-content:space-between;flex-wrap:wrap;gap:4px 12px;padding:7px 0}
dl>div+div{border-top:1px solid var(--line)}
dt{color:var(--muted)}dd{margin:0;text-align:right}
footer{border-top:1px solid var(--line);padding:16px 24px;background:rgb(0 0 0 / 22%)}
button{width:100%;min-height:42px;border:0;border-radius:4px;background:var(--accent);color:#121316;font:inherit;font-weight:650;cursor:pointer}
button.danger{background:var(--danger)}
button:hover{filter:brightness(1.12)}button:focus-visible{outline:2px solid var(--text);outline-offset:3px}
small{display:block;text-align:center;margin-top:10px;font-size:12px;color:var(--muted)}
`;
var rows = (lines) => `<dl>${lines.map(([name, value]) => `<div><dt>${escape(name)}</dt><dd>${escape(value)}</dd></div>`).join("")}</dl>`;
var form = (action, csrf, button, danger) => `<form action="${escape(action)}" method="post"><input type="hidden" name="csrf" value="${escape(csrf)}"><button type="submit"${danger ? ' class="danger"' : ""}>${escape(button)}</button></form>`;
function body(screen) {
  switch (screen.state) {
    case "consent":
      return `<section><h1>${escape(screen.title)}</h1><p>Check that this code is the one in the game.</p><div class="code">${escape(screen.code)}</div>${rows([...screen.lines, ["Steam ID", screen.steamId]])}
<p>${escape(screen.warning)}</p></section>
<footer>${form(screen.action, screen.csrf, screen.button, false)}${screen.steam ? "<small>Only enter your Steam password on steamcommunity.com.</small>" : ""}</footer>`;
    case "confirm":
      return `<section><h1>${escape(screen.what)}</h1><p>You asked for this in the game. It runs only once you confirm it here.</p>${rows(screen.lines)}</section>
<footer>${form(screen.action, screen.csrf, "Confirm", screen.danger)}<small>If you didn't ask for this, close the page. Nothing happens then.</small></footer>`;
    case "done":
      return `<section><h1>${escape(screen.title)}</h1><p>${escape(screen.message)}</p></section>`;
    case "failed":
      return `<section><h1>That didn't work</h1><p>${escape(screen.message)}</p></section>`;
  }
}
function page(screen, status, cookies = []) {
  const html = `<!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1"><meta name="robots" content="noindex"><title>Superuser network</title><style>${style}</style></head><body><main><header>SUPERUSER NETWORK</header>${body(screen)}</main></body></html>`;
  const response = new Response(html, {
    status,
    headers: {
      "content-type": "text/html; charset=utf-8",
      "cache-control": "no-store",
      "x-content-type-options": "nosniff",
      "x-frame-options": "DENY",
      "referrer-policy": "same-origin",
      "content-security-policy": "default-src 'none'; style-src 'unsafe-inline'; base-uri 'none'; frame-ancestors 'none'; form-action 'self' https://steamcommunity.com"
    }
  });
  for (const cookie of cookies) response.headers.append("set-cookie", cookie);
  return response;
}

// src/steam.ts
var NAMESPACE = "http://specs.openid.net/auth/2.0";
var LOGIN_MS = 12 * 60 * 6e4;
var INVALID = "Steam didn't confirm this sign-in. Use the same Steam account as in the game and start again in Superuser.";
var STEAM = {
  endpoint: "https://steamcommunity.com/openid/login",
  async check(answer2) {
    const response = await fetch(this.endpoint, {
      method: "POST",
      redirect: "manual",
      signal: AbortSignal.timeout(8e3),
      headers: { "content-type": "application/x-www-form-urlencoded" },
      body: answer2.toString()
    });
    if (response.status !== 200) throw new Error(`Steam answered ${response.status}`);
    const lines = (await response.text()).slice(0, 1024).split(/\r?\n/);
    return lines.filter((line) => line.startsWith("is_valid:")).join() === "is_valid:true" && lines.every((line) => line === "" || line === "is_valid:true" || line === `ns:${NAMESPACE}`);
  }
};
async function displayCode(api, device) {
  const mac = await hmacHex(await api.key(), `superuser/network/code/v1
${device}`);
  return (Number.parseInt(mac.slice(0, 12), 16) % 1e6).toString().padStart(6, "0");
}
var Pages = class {
  #api;
  #steam;
  constructor(api, steam) {
    this.#api = api;
    this.#steam = steam;
  }
  async handle(request, base, path, search) {
    try {
      const url = new URL(base + path + search);
      const get = request.method === "GET";
      if (!get && request.method !== "POST") throw new Refusal("bad", "Unsupported request.");
      if (path === "/steam/link" && get) return await this.#consent(url, base);
      if (path === "/steam/confirm" && !get) return await this.#start(request, url, base);
      if (path === "/steam/return" && get) return await this.#return(request, url, base);
      if (path === "/confirm") return await (get ? this.#ask(request, url, base) : this.#confirm(request, url, base));
      throw new Refusal("missing", "There is no such page.");
    } catch (error) {
      if (!(error instanceof Refusal)) console.error(`page ${path} failed: ${error instanceof Error ? error.message : String(error)}`);
      const known = error instanceof Refusal ? error : new Refusal("busy", "The backend couldn't do this now. Try again.");
      return page({ state: "failed", message: known.message }, known.code === "busy" ? 503 : known.code === "missing" ? 404 : 403);
    }
  }
  // A __Host- cookie can't be set by another host or read by a script. It needs https, which a server on localhost lacks
  #cookie(base, name, value, seconds) {
    const secure = base.startsWith("https:");
    return `${secure ? "__Host-" : ""}${name}=${value}; Path=/; Max-Age=${seconds}; HttpOnly; SameSite=Lax${secure ? "; Secure" : ""}`;
  }
  #read(request, base, name) {
    const full = (base.startsWith("https:") ? "__Host-" : "") + name;
    const cookies = (request.headers.get("cookie") ?? "").slice(0, 8192).split(/;\s*/);
    const found = cookies.filter((cookie) => cookie.startsWith(`${full}=`));
    return found.length === 1 ? found[0].slice(full.length + 1) : "";
  }
  async #login(request, base) {
    const match = /^(\d{17})\.(\d{13})\.([0-9a-f]{64})$/.exec(this.#read(request, base, "SuperuserLogin"));
    if (!match || Number(match[2]) <= this.#api.now()) return "";
    return await verify(await this.#api.key(), `superuser/network/login/v1
${match[1]}
${match[2]}`, match[3]) ? match[1] : "";
  }
  async #loginCookie(base, steam) {
    const until = this.#api.now() + LOGIN_MS;
    const mac = await hmacHex(await this.#api.key(), `superuser/network/login/v1
${steam}
${until}`);
    return this.#cookie(base, "SuperuserLogin", `${steam}.${until}.${mac}`, LOGIN_MS / 1e3);
  }
  /** The form's token belongs to this browser and this one thing. */
  async #formToken(flow, about) {
    return hmacHex(await this.#api.key(), `superuser/network/form/v1
${flow}
${about}`);
  }
  async #checkForm(request, base, about) {
    const flow = this.#read(request, base, "SuperuserFlow");
    const type = request.headers.get("content-type") ?? "";
    const body2 = /^application\/x-www-form-urlencoded(?:;|$)/i.test(type) ? (await request.text()).slice(0, 200) : "";
    const sent = /^csrf=([0-9a-f]{64})$/.exec(body2)?.[1];
    if (request.headers.get("origin") !== new URL(base).origin || !HEX32.test(flow) || !sent || !await verify(await this.#api.key(), `superuser/network/form/v1
${flow}
${about}`, sent))
      throw new Refusal("denied", "This page is out of date. Open it again from the game.");
  }
  async #open(device) {
    const signIn = device && HEX32.test(device) ? await this.#api.store.signIn(device, this.#api.now()) : null;
    if (!signIn || signIn.response_nonce !== "") throw new Refusal("denied", SIGN_IN_EXPIRED);
    return signIn;
  }
  async #consent(url, base) {
    const signIn = await this.#open(url.searchParams.get("device"));
    const flow = randomId();
    const detail = JSON.parse(signIn.detail);
    const pair = signIn.purpose === "pair";
    if (signIn.purpose === "login") throw new Refusal("denied", SIGN_IN_EXPIRED);
    return page(
      {
        state: "consent",
        title: pair ? "Link a server to your network" : "Open a remote session",
        code: await displayCode(this.#api, signIn.device),
        steamId: signIn.steam_id,
        lines: pair ? [["Server", detail.name]] : [
          ["You play on", detail.origin_name],
          ["You will manage", detail.target_name],
          ["Lasts at most", "30 minutes"]
        ],
        warning: pair ? "The server can then ban and gag players on your whole network. Only continue if you started this in the game." : "The server you play on can then kick and message players there for you. Only continue if you started this in the game and trust that server.",
        action: `${base}/steam/confirm?device=${signIn.device}`,
        csrf: await this.#formToken(flow, `sign-in ${signIn.device}`),
        button: "Continue with Steam",
        steam: true
      },
      200,
      [this.#cookie(base, "SuperuserFlow", flow, 600)]
    );
  }
  async #start(request, url, base) {
    const signIn = await this.#open(url.searchParams.get("device"));
    await this.#checkForm(request, base, `sign-in ${signIn.device}`);
    if (signIn.purpose === "remote" && await this.#login(request, base) === signIn.steam_id) {
      if (!await this.#api.store.claimSignIn(signIn.device, `login ${signIn.device}`, this.#api.now())) throw new Refusal("denied", SIGN_IN_EXPIRED);
      return this.#finish(signIn, base, []);
    }
    return this.#toSteam(base, signIn.device, this.#read(request, base, "SuperuserFlow"));
  }
  async #toSteam(base, device, flow, cookies = []) {
    const select = `${NAMESPACE}/identifier_select`;
    const query = new URLSearchParams({
      "openid.ns": NAMESPACE,
      "openid.mode": "checkid_setup",
      "openid.realm": `${base}/`,
      "openid.return_to": await this.#returnTo(base, device, flow),
      "openid.claimed_id": select,
      "openid.identity": select
    });
    const response = new Response(null, { status: 303, headers: { location: `${this.#steam.endpoint}?${query}`, "cache-control": "no-store", "referrer-policy": "no-referrer" } });
    for (const cookie of cookies) response.headers.append("set-cookie", cookie);
    return response;
  }
  async #returnTo(base, device, flow) {
    return `${base}/steam/return?device=${device}&state=${await this.#formToken(flow, `return ${device}`)}`;
  }
  async #return(request, url, base) {
    const { device, steam, nonce, data } = await this.#assertion(request, url, base);
    const now = this.#api.now();
    const signIn = await this.#open(device);
    if (signIn.steam_id !== steam) throw new Refusal("denied", INVALID);
    if (!await this.#api.store.claimSignIn(device, nonce, now)) throw new Refusal("denied", SIGN_IN_EXPIRED);
    let valid;
    try {
      valid = await this.#steam.check(data);
    } catch {
      await this.#api.store.dropSignIn(device);
      throw new Refusal("busy", STEAM_DOWN);
    }
    if (!valid) {
      await this.#api.store.dropSignIn(device);
      throw new Refusal("denied", INVALID);
    }
    return this.#finish(signIn, base, [await this.#loginCookie(base, steam)]);
  }
  /** Steam's answer, checked for everything that can be checked without Steam. */
  async #assertion(request, url, base) {
    const invalid = () => new Refusal("denied", INVALID);
    const params = url.searchParams;
    const device = params.get("device") ?? "";
    const state = params.get("state") ?? "";
    const flow = this.#read(request, base, "SuperuserFlow");
    if (url.search.length > 4096 || !HEX32.test(device) || !HEX64.test(state) || !HEX32.test(flow)) throw invalid();
    const returnTo = await this.#returnTo(base, device, flow);
    if (returnTo !== `${base}/steam/return?device=${device}&state=${state}`) throw invalid();
    const required = ["op_endpoint", "identity", "claimed_id", "return_to", "response_nonce", "assoc_handle"];
    const fields = [...required, "ns", "mode", "signed", "sig"];
    const data = new URLSearchParams();
    for (const field of fields) {
      const value = params.get(`openid.${field}`);
      if (!value || !/^[\x21-\x7e]{1,512}$/.test(value)) throw invalid();
      data.set(`openid.${field}`, value);
    }
    const signed = data.get("openid.signed").split(",");
    const identity = data.get("openid.identity");
    const steam = /^https:\/\/steamcommunity\.com\/openid\/id\/(\d{17})$/.exec(identity)?.[1] ?? "";
    const nonce = data.get("openid.response_nonce");
    const age = this.#api.now() - Date.parse(nonce.slice(0, 20));
    if (
      // Exactly these fields: no duplicates, no extensions, nothing unsigned
      params.size !== fields.length + 2 || data.get("openid.ns") !== NAMESPACE || data.get("openid.mode") !== "id_res" || data.get("openid.op_endpoint") !== this.#steam.endpoint || data.get("openid.claimed_id") !== identity || data.get("openid.return_to") !== returnTo || !isSteamId(steam) || required.some((name) => !signed.includes(name)) || !Number.isFinite(age) || age > 5 * 6e4 || age < -6e4
    )
      throw invalid();
    data.set("openid.mode", "check_authentication");
    return { device, steam, nonce, data };
  }
  async #finish(signIn, base, cookies) {
    if (signIn.purpose === "login") {
      const { command } = JSON.parse(signIn.detail);
      await this.#api.store.dropSignIn(signIn.device);
      const response = new Response(null, { status: 303, headers: { location: `${base}/confirm?c=${command}`, "cache-control": "no-store" } });
      for (const cookie of cookies) response.headers.append("set-cookie", cookie);
      return response;
    }
    const pair = signIn.purpose === "pair";
    const done = pair ? await this.#api.finishPairing(signIn.device, signIn.detail, signIn.steam_id) : await this.#api.finishSession(signIn.device, signIn.detail, signIn.steam_id);
    if (!done) throw new Refusal("denied", SIGN_IN_EXPIRED);
    return page({ state: "done", title: pair ? "The server is linked" : "The remote session is open", message: "Go back to the game. You can close this page." }, 200, cookies);
  }
  // ---- Confirming one command
  async #shown(url) {
    const id = url.searchParams.get("c") ?? "";
    const shown = await this.#api.confirmation(id);
    if (!shown) throw new Refusal("missing", "There is nothing to confirm. The command ran out, was cancelled or was confirmed already.");
    return { id, ...shown };
  }
  async #ask(request, url, base) {
    const { id, command, what, details, target, origin, local } = await this.#shown(url);
    const flow = randomId();
    const cookie = this.#cookie(base, "SuperuserFlow", flow, 600);
    if (await this.#login(request, base) !== command.actor_steam_id) {
      const device = randomId();
      const now = this.#api.now();
      await this.#api.store.addSignIn({ device, purpose: "login", steam_id: command.actor_steam_id, detail: JSON.stringify({ command: id }), response_nonce: "", expires_at: command.expires_at }, now);
      return this.#toSteam(base, device, flow, [cookie]);
    }
    const left = Math.max(1, Math.ceil((command.expires_at - this.#api.now()) / 1e3));
    return page(
      {
        state: "confirm",
        what,
        lines: [
          ...details,
          ["On", local ? `This server: ${target}` : target],
          ["Asked from", origin],
          ["By", `${command.actor_name} (${command.actor_steam_id})`],
          ["Time left", left >= 60 ? `${Math.floor(left / 60)} min ${left % 60} s` : `${left} s`]
        ],
        action: `${base}/confirm?c=${id}`,
        csrf: await this.#formToken(flow, `confirm ${id} ${command.actor_steam_id}`),
        danger: command.action === "restart_server" || command.action === "revoke_server"
      },
      200,
      [cookie]
    );
  }
  async #confirm(request, url, base) {
    const { id, what } = await this.#shown(url);
    const steam = await this.#login(request, base);
    if (steam === "") throw new Refusal("denied", "You are signed out. Open the page again from the game.");
    await this.#checkForm(request, base, `confirm ${id} ${steam}`);
    if (!await this.#api.confirm(id, steam)) throw new Refusal("denied", "This can't be confirmed any more: the session ended, or your rank no longer allows it.");
    return page({ state: "done", title: "Confirmed", message: `${what} Go back to the game to see the result.` }, 200);
  }
};

// src/route.ts
var CLOCK_MS = 5 * 6e4;
var MOST_PIECES = 64;
var MOST_PIECE_CHARS = 6e3;
var MOST_ANSWER_BYTES = 2097152;
var MOST_BODY_BYTES = 512e3;
var VALUE = /^[A-Za-z0-9_-]*$/;
var TIME = /^\d{13}$/;
var REQUESTS = {
  "pair/start": ["steam", "name", "address"],
  "pair/poll": ["w", "device"],
  sync: ["w", "s", "x", "h", "v", "b", "u", "i", "c", "d"],
  piece: ["w", "u", "i", "c", "d"],
  load: ["w", "a", "z"],
  history: ["w", "q"],
  leave: ["w"],
  "remote/open": ["w", "to", "steam", "name"],
  "remote/queue": ["w", "u", "i", "c", "d"],
  "remote/cancel": ["w", "c"],
  "remote/end": ["w", "c"]
};
function createNetwork(options) {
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
      if (problem) return new Response(`${problem}
`, { status: 503 });
      return pages.handle(request, base, path, url.search);
    }
    if (path === "/") return new Response(`Superuser network backend. ${problem ?? "It is ready: enter this address in the Network menu in the game."}
`, { headers: { "content-type": "text/plain; charset=utf-8" } });
    const result = await answer(async () => {
      if (problem) throw new Refusal("setup", problem);
      return json(api, request, path, url.searchParams, base);
    }, `${request.method} ${path}`);
    return Response.json(result, { status: result.ok ? 200 : HTTP_STATUS[result.code], headers: { "cache-control": "no-store" } });
  };
}
async function answer(run, what) {
  try {
    return { ok: true, ...await run() };
  } catch (error) {
    if (error instanceof Refusal) return { ok: false, code: error.code, error: error.message };
    console.error(`${what} failed: ${error instanceof Error ? error.message : String(error)}`);
    return { ok: false, code: "busy", error: "The network's database didn't answer. Superuser tries again by itself." };
  }
}
async function picture(value) {
  let bytes = new TextEncoder().encode(JSON.stringify(value));
  if (bytes.length > MOST_ANSWER_BYTES) bytes = new TextEncoder().encode(JSON.stringify({ ok: false, code: "limit", error: "The answer is too large." }));
  return new Response(await encode(bytes), { headers: { "content-type": "image/png", "cache-control": "no-store" } });
}
function pack(value) {
  const packed = { ...value };
  if (value.punishments) packed.punishments = value.punishments.map(packPunishment);
  if (value.staff) packed.staff = value.staff.map(packStaff);
  if (value.audit) packed.audit = value.audit.map(packAudit);
  return packed;
}
function readTime(api, value) {
  if (!value || !TIME.test(value)) throw bad("t");
  const time = Number(value);
  if (Math.abs(time - api.now()) > CLOCK_MS) throw new Refusal("clock", "The game server's clock is more than five minutes off. Correct it and try again.");
  return time;
}
function readNumber(value, most, name) {
  if (!value || !/^\d{1,16}$/.test(value) || Number(value) > most) throw bad(name);
  return Number(value);
}
function decode(value, name) {
  const decoded = decodeText(value);
  if (decoded === null) throw bad(name);
  return decoded;
}
function decodeJson(value, name) {
  try {
    return JSON.parse(decode(value, name));
  } catch {
    throw bad(name);
  }
}
async function game(api, name, query, base) {
  const cut = query.lastIndexOf("&sig=");
  const signature = cut < 0 ? "" : query.slice(cut + 5);
  if (!HEX64.test(signature)) throw bad("it isn't signed");
  const signed = query.slice(0, cut);
  const params = /* @__PURE__ */ new Map();
  for (const part of signed.split("&")) {
    const eq = part.indexOf("=");
    const key = part.slice(0, Math.max(0, eq));
    if (params.has(key) || key !== "n" && key !== "t" && !REQUESTS[name].includes(key) || !VALUE.test(part.slice(eq + 1))) throw bad(`the parameter "${key.slice(0, 20)}"`);
    params.set(key, part.slice(eq + 1));
  }
  const get = (key) => {
    const value = params.get(key);
    if (value === void 0) throw bad(`${key} is missing`);
    return value;
  };
  for (const key of REQUESTS[name]) get(key);
  const proves = (key) => verify(key, `${name}?${signed}`, signature);
  if (name === "pair/start") {
    if (!await proves(api.secrets.pairingSecret)) throw new Refusal("auth", WRONG_SECRET);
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
  if (!caller || !await proves(caller.token)) throw new Refusal("auth", NOT_LINKED);
  const sentAt = readTime(api, params.get("t"));
  await api.admit(caller);
  return operate(api, caller, name, get, sentAt, base);
}
async function operate(api, caller, name, get, sentAt, base) {
  const here = caller.server.server_id;
  const joined = async () => {
    const { upload, count, text: text2 } = readPiece(get, true);
    const earlier = await api.store.readPieces(here, upload, count - 1);
    if (earlier === null) throw new Refusal("pieces", "Part of the upload is missing. Send it again.");
    const value = decodeJson([...earlier, text2].join(""), "the upload");
    if (count > 1) await api.store.dropPieces(here, upload);
    return value;
  };
  switch (name) {
    case "piece": {
      const { upload, index, count, text: text2 } = readPiece(get);
      if (index >= count - 1) throw bad("the last piece travels with sync");
      await api.store.savePiece(here, upload, index, text2);
      return {};
    }
    case "sync": {
      let batch = null;
      if (get("c") !== "0") batch = readBatch(await joined());
      if (batch) batch.changes = batch.changes.map(unpackChange);
      return api.sync(caller, readSync(get, sentAt, batch));
    }
    case "load":
      return api.load(caller, readNumber(get("a"), Number.MAX_SAFE_INTEGER, "a"), readNumber(get("z"), Number.MAX_SAFE_INTEGER, "z"));
    case "history":
      return api.history(get("q"));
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
      return api.endSession(caller, get("c"));
  }
}
var withPage = (answer2, base) => answer2.confirm ? { ...answer2, url: `${base}/confirm?c=${answer2.command.id}` } : answer2;
function readObject(value) {
  if (typeof value !== "object" || value === null || Array.isArray(value)) throw bad("it isn't an object");
  return value;
}
function readPiece(get, last = false) {
  const upload = readNumber(get("u"), Number.MAX_SAFE_INTEGER, "u");
  const count = readNumber(get("c"), MOST_PIECES, "c");
  const index = readNumber(get("i"), MOST_PIECES, "i");
  const text2 = get("d");
  if (count < 1 || last && index !== count - 1 || text2.length < 1 || text2.length > MOST_PIECE_CHARS) throw bad("a piece of the upload");
  return { upload, count, index, text: text2 };
}
function readSync(get, sentAt, batch) {
  const view = get("v") === "-" ? { list: "", looks: [] } : readObject(decodeJson(get("v"), "v"));
  return {
    cursor: readNumber(get("s"), Number.MAX_SAFE_INTEGER, "s"),
    inbox: get("x") === "-1" ? -1 : readNumber(get("x"), Number.MAX_SAFE_INTEGER, "x"),
    hold: readNumber(get("h"), 6e4, "h"),
    list: isSteamId(view.list) ? view.list : "",
    looks: readLooks(view.looks ?? []),
    beat: readBeat(decodeJson(get("b"), "b"), sentAt),
    batch
  };
}
async function json(api, request, path, search, base) {
  const method = request.method;
  const parts = path.slice(1).split("/").map(decodeURIComponent);
  const body2 = method === "GET" ? {} : await readBody(request);
  const string = (key) => typeof body2[key] === "string" ? body2[key] : "";
  const is = (verb, ...shape) => method === verb && parts.length === shape.length && shape.every((part, i) => part === ":" || part === parts[i]);
  const bearer = /^Bearer (([0-9a-f]{32})\.[0-9a-f]{64})$/.exec(request.headers.get("authorization") ?? "");
  const now = api.now();
  if (is("POST", "pair")) {
    if (!await sameSecret(string("pairing_secret"), api.secrets.pairingSecret)) throw new Refusal("auth", WRONG_SECRET);
    const { device, server_id, token } = await api.pairStart(string("owner_steam_id"), string("name"), string("address"));
    return { server_id, server_token: token, device, code: await displayCode(api, device), url: `${base}/steam/link?device=${device}`, linked: false };
  }
  if (!bearer) throw new Refusal("auth", NOT_LINKED);
  const [, given, serverId] = bearer;
  const isToken = async (token) => sameSecret(given, token);
  if (is("GET", "pair")) {
    const device = search.get("device") ?? "";
    if (!HEX32.test(device)) throw bad("device");
    return { linked: await api.pairPoll(device, serverId, isToken) };
  }
  const caller = await api.caller(serverId);
  if (!caller || !await isToken(caller.token)) throw new Refusal("auth", NOT_LINKED);
  await api.admit(caller);
  const change = async (entry) => {
    const answer2 = await api.sync(caller, { cursor: caller.seq, inbox: null, hold: 0, list: "", looks: [], beat: null, batch: readBatch({ changes: [entry] }) });
    const [refused] = answer2.refused;
    if (refused) throw new Refusal(refused[1], refused[2]);
    return { id: entry.id };
  };
  const owner = async (action, payload) => withPage(await api.queue(caller, { id: body2.id, action, payload, steam: body2.steam_id, name: body2.actor_name }), base);
  const query = (key, most) => search.has(key) ? readNumber(search.get(key), most, key) : 0;
  if (is("GET", "sync")) {
    const live = caller.server;
    const beat = search.has("players") ? { live: { ...live, player_count: query("players", 1024) }, remote_enabled: live.remote_enabled, sent_at: now } : null;
    if (beat) {
      const { player_count, max_players, current_map, started_at, tickrate, avg_frame_ms } = beat.live;
      beat.live = { player_count, max_players, current_map, started_at, tickrate, avg_frame_ms };
    }
    return api.sync(caller, { cursor: query("since", Number.MAX_SAFE_INTEGER), inbox: search.has("inbox") ? query("inbox", Number.MAX_SAFE_INTEGER) : null, hold: query("wait", 6e4), list: "", looks: [], beat, batch: null });
  }
  if (is("POST", "sync")) {
    const n = (key, otherwise) => typeof body2[key] === "number" && Number.isSafeInteger(body2[key]) ? body2[key] : otherwise;
    return api.sync(caller, {
      cursor: n("since", 0),
      inbox: n("inbox", -1),
      hold: n("wait", 0),
      list: isSteamId(body2.list) ? body2.list : "",
      looks: readLooks(body2.looks ?? []),
      beat: body2.beat === void 0 ? null : readBeat(body2.beat, now),
      batch: body2.batch === void 0 ? null : readBatch(body2.batch)
    });
  }
  if (is("GET", "load")) return api.load(caller, query("from", Number.MAX_SAFE_INTEGER), query("to", Number.MAX_SAFE_INTEGER));
  if (is("GET", "servers")) return api.serverList(caller);
  if (is("GET", "history", ":")) return api.history(parts[1]);
  if (is("POST", "punishments")) return change({ created: now, ...body2, op: "punish" });
  if (is("POST", "punishments", ":", "revoke"))
    return body2.steam_id === void 0 ? change({ ...body2, op: "revoke", punishment: parts[1] }) : owner("revoke_punishment", { punishment: parts[1], reason: body2.reason });
  if (is("POST", "staff")) return change({ scope: "global", ...body2, op: "staff" });
  if (is("DELETE", "staff", ":")) return change({ actor: "console", id: randomId(), ...body2, op: "staff", steam: parts[1], rank: "", scope: "global" });
  if (is("POST", "servers", ":", "revoke")) return owner("revoke_server", { server: parts[1], window: body2.window ?? "none" });
  if (is("PATCH", "config")) return owner("change_config", body2);
  if (is("POST", "remote-sessions")) {
    const { device } = await api.openSession(caller, string("target_server_id"), string("steam_id"), string("actor_name"));
    return { code: await displayCode(api, device), url: `${base}/steam/link?device=${device}` };
  }
  if (is("DELETE", "remote-sessions", ":")) return api.endSession(caller, parts[1]);
  if (is("POST", "remote-commands")) return withPage(await api.queue(caller, { id: body2.id, session: body2.session_id, action: body2.action, payload: body2.payload, target: body2.target_server_id, steam: body2.steam_id, name: body2.actor_name }), base);
  if (is("DELETE", "remote-commands", ":")) return api.cancel(caller, parts[1]);
  if (is("POST", "remote-commands", ":", "ack")) {
    const batch = readBatch({ acks: [[parts[1], body2.status, body2.message ?? ""]] });
    await api.sync(caller, { cursor: caller.seq, inbox: null, hold: 0, list: "", looks: [], beat: null, batch });
    return {};
  }
  throw new Refusal("missing", "There is no such request.");
}
async function readBody(request) {
  const text2 = await request.text();
  if (text2.length > MOST_BODY_BYTES) throw bad("the body is too large");
  if (text2 === "") return {};
  try {
    return readObject(JSON.parse(text2));
  } catch {
    throw bad("the body isn't a JSON object");
  }
}

// adapters/sql.ts
var SEQ = "(SELECT value FROM network_config WHERE key = 'seq')";
var SENT_KEPT_MS = 6e5;
var MINUTE_MS = 6e4;
var LIVE_COLUMNS = `server_id, name, address, token_hash, token_salt, status, player_count, last_seen_at, created_at, seq, gamemode,
  current_map, max_players, started_at, tickrate, avg_frame_ms, poll_ms, beat_at, inbox, viewed_until, punishment_count, remote_enabled, abilities, version, format`;
var STAFF = `SELECT s.*, (SELECT json_group_array(r.server_id) FROM staff_rank_servers r WHERE r.steam_id = s.steam_id) AS servers FROM staff_ranks s`;
var IN_FORCE = "revoked = 0 AND (expires_at = 0 OR expires_at > ?1)";
var VIEW_COLUMNS = "view_id, origin_server_id, target_server_id, steam_id, sections, until";
var JSON_KEYS = /* @__PURE__ */ new Set(["rank_permissions"]);
var toServer = (row) => ({ ...row, remote_enabled: row.remote_enabled === 1, abilities: JSON.parse(String(row.abilities)) });
var toListed = (row) => {
  const { enabled_modules, online_players, maps, ...rest } = row;
  const details = enabled_modules === null ? null : { modules: JSON.parse(String(enabled_modules)), players: JSON.parse(String(online_players)), maps: JSON.parse(String(maps)) };
  return { ...toServer(rest), details };
};
var toPunishment = (row) => ({ ...row, revoked: row.revoked === 1 });
var toStaff = (row) => ({ ...row, servers: JSON.parse(String(row.servers)) });
var SqlStore = class {
  name;
  #db;
  constructor(name, driver) {
    this.name = name;
    this.#db = driver;
  }
  // ---- Reading
  async glance(serverId, day) {
    const [row] = await this.#db.all([
      `SELECT ${SEQ} AS store_seq, (SELECT request_count FROM daily_usage WHERE utc_date = ?2) AS used, ${LIVE_COLUMNS}
       FROM (SELECT 1) LEFT JOIN servers ON server_id = ?1`,
      serverId,
      day
    ]);
    const { store_seq, used, ...server } = row;
    return { server: server.server_id === null ? null : toServer(server), seq: Number(store_seq), used: Number(used ?? 0) };
  }
  async pulse(serverId, watched) {
    const [row] = await this.#db.all([
      `SELECT ${SEQ} AS seq, inbox, status, (SELECT last_seen_at FROM servers WHERE server_id = NULLIF(?2, '')) AS watched
       FROM (SELECT 1) LEFT JOIN servers ON server_id = ?1`,
      serverId,
      watched
    ]);
    return { seq: Number(row.seq), inbox: Number(row.inbox ?? 0), active: row.status === "active", watched: Number(row.watched ?? 0) };
  }
  async signingKey(fresh) {
    const [, kept] = await this.#db.batch([
      ["INSERT OR IGNORE INTO network_config (key, value) VALUES ('signing_key', ?1)", fresh],
      ["SELECT value FROM network_config WHERE key = 'signing_key'"]
    ]);
    return String(kept.rows[0].value);
  }
  async config(defaults) {
    let rows2 = await this.#db.all(["SELECT key, value FROM network_config"]);
    if (!rows2.some((row) => row.key === "host_mode")) {
      const { seq: _seq, ...values } = defaults;
      await this.#db.batch([["INSERT OR IGNORE INTO network_config (key, value) SELECT value ->> 0, value ->> 1 FROM json_each(?1)", configRows(values)]]);
      rows2 = await this.#db.all(["SELECT key, value FROM network_config"]);
    }
    const at = new Map(rows2.map((row) => [String(row.key), row.value]));
    return {
      host_mode: at.get("host_mode"),
      daily_budget: Number(at.get("daily_budget")),
      base_poll_ms: Number(at.get("base_poll_ms")),
      owner_steam_id: String(at.get("owner_steam_id")),
      main_server_id: String(at.get("main_server_id")),
      rank_permissions: JSON.parse(String(at.get("rank_permissions"))),
      confirm_all: Number(at.get("confirm_all")) === 1,
      active_servers: Number(at.get("active_servers")),
      seq: Number(at.get("config_seq"))
    };
  }
  async servers() {
    return (await this.#db.all([`SELECT ${LIVE_COLUMNS}, NULL AS enabled_modules, NULL AS online_players, NULL AS maps FROM servers ORDER BY created_at, server_id`])).map(toListed);
  }
  async server(serverId) {
    const [row] = await this.#db.all(["SELECT * FROM servers WHERE server_id = ?1", serverId]);
    return row ? toListed(row) : null;
  }
  async punishments(ids) {
    return (await this.#db.all(["SELECT * FROM punishments WHERE id IN (SELECT value FROM json_each(?1))", JSON.stringify(ids)])).map(toPunishment);
  }
  async staffMember(steamId) {
    return (await this.staff([steamId]))[0] ?? null;
  }
  async staff(steamIds) {
    return (await this.#db.all([`${STAFF} WHERE s.steam_id IN (SELECT value FROM json_each(?1))`, JSON.stringify(steamIds)])).map(toStaff);
  }
  async undoable(serverId, since) {
    const [row] = await this.#db.all(["SELECT COUNT(*) AS n FROM punishments WHERE origin_server_id = ?1 AND revoked = 0 AND received_at >= ?2", serverId, since]);
    return Number(row.n);
  }
  async applied(ids) {
    return (await this.#db.all(["SELECT id FROM audit_log WHERE id IN (SELECT value FROM json_each(?1))", JSON.stringify(ids)])).map((row) => String(row.id));
  }
  async history(steamId, most) {
    return (await this.#db.all(["SELECT * FROM punishments WHERE target_steam_id = ?1 ORDER BY created_at DESC, seq DESC LIMIT ?2", steamId, most])).map(toPunishment);
  }
  async changes(after, most) {
    const range = "seq > ?1 ORDER BY seq LIMIT ?2";
    const [head, punishments, staff, servers, audit] = await this.#db.batch([
      [`SELECT ${SEQ} AS seq`],
      [`SELECT * FROM punishments WHERE ${range}`, after, most + 1],
      [`${STAFF} WHERE s.${range.replace("BY seq", "BY s.seq")}`, after, most + 1],
      [`SELECT ${LIVE_COLUMNS} FROM servers WHERE ${range}`, after, most + 1],
      [`SELECT * FROM audit_log WHERE ${range}`, after, most + 1]
    ]);
    const tables = [punishments, staff, servers, audit];
    const numbers = tables.flatMap((table) => table.rows.map((row) => Number(row.seq))).sort((a, b) => a - b);
    const more = numbers.length > most;
    const cursor = more ? numbers[most - 1] : Number(head.rows[0].seq);
    const within = (table) => table.rows.filter((row) => Number(row.seq) <= cursor);
    return {
      cursor,
      more,
      punishments: within(punishments).map(toPunishment),
      staff: within(staff).map(toStaff),
      servers: within(servers).map(toServer),
      audit: within(audit)
    };
  }
  async loadPlan(now, size) {
    const [head, marks] = await this.#db.batch([
      [`SELECT ${SEQ} AS seq`],
      [
        `SELECT seq FROM (SELECT seq, ROW_NUMBER() OVER (ORDER BY seq) AS n, COUNT(*) OVER () AS total FROM punishments WHERE ${IN_FORCE})
         WHERE n % ?2 = 0 AND n < total ORDER BY seq`,
        now,
        size
      ]
    ]);
    return { seq: Number(head.rows[0].seq), marks: marks.rows.map((row) => Number(row.seq)) };
  }
  async loadPage(after, until, now) {
    return (await this.#db.all([`SELECT * FROM punishments WHERE seq > ?2 AND seq <= ?3 AND ${IN_FORCE} ORDER BY seq`, now, after, until])).map(toPunishment);
  }
  async loadStaff() {
    return (await this.#db.all([`${STAFF} WHERE s.rank_id <> '' ORDER BY s.seq`])).map(toStaff);
  }
  async loadAudit(most) {
    return (await this.#db.all(["SELECT * FROM audit_log ORDER BY seq DESC LIMIT ?1", most])).reverse();
  }
  // ---- Changing
  async apply(serverId, plan, now) {
    const staffFrom = plan.punishments.length;
    const serverAt = staffFrom + plan.staff.length;
    const auditFrom = serverAt + (plan.profile ? 1 : 0);
    const total = auditFrom + plan.audit.length;
    const active = "EXISTS (SELECT 1 FROM servers WHERE server_id = ?1 AND status = 'active')";
    const number = (offset) => `${SEQ} - ${total} + ${offset} + 1`;
    const statements = [[`UPDATE network_config SET value = value + ?2 WHERE key = 'seq' AND ${active}`, serverId, total]];
    if (plan.punishments.length) {
      const list = JSON.stringify(plan.punishments);
      statements.push([
        `UPDATE servers SET punishment_count = punishment_count
           + (SELECT COUNT(*) FROM json_each(?2) WHERE value ->> 'origin_server_id' = ?1 AND value ->> 'id' NOT IN (SELECT id FROM punishments))
         WHERE server_id = ?1 AND status = 'active'`,
        serverId,
        list
      ]);
      const columns = "id, type, target_steam_id, target_name, reason, expires_at, actor_steam_id, actor_name, origin_server_id, target_server_id, points, revoked, revoked_by, revoke_reason, created_at, received_at, updated_at";
      statements.push([
        `INSERT INTO punishments (seq, ${columns})
         SELECT ${number("key")}, ${columns.split(", ").map((c) => `value ->> '${c}'`).join(", ")} FROM json_each(?2) WHERE ${active}
         ON CONFLICT (id) DO UPDATE SET seq = excluded.seq, reason = excluded.reason, expires_at = excluded.expires_at, updated_at = excluded.updated_at,
           revoked = MAX(revoked, excluded.revoked),
           revoked_by = CASE WHEN revoked = 1 THEN revoked_by ELSE excluded.revoked_by END,
           revoke_reason = CASE WHEN revoked = 1 THEN revoke_reason ELSE excluded.revoke_reason END`,
        serverId,
        list
      ]);
    }
    if (plan.staff.length) {
      const list = JSON.stringify(plan.staff);
      const columns = ["steam_id", "name", "rank_id", "scope", "origin_server_id", "updated_by", "updated_at"];
      statements.push([
        `INSERT INTO staff_ranks (seq, ${columns.join(", ")})
         SELECT ${number(`${staffFrom} + key`)}, ${columns.map((c) => `value ->> '${c}'`).join(", ")} FROM json_each(?2) WHERE ${active}
         ON CONFLICT (steam_id) DO UPDATE SET seq = excluded.seq, ${columns.slice(1).map((c) => `${c} = excluded.${c}`).join(", ")}`,
        serverId,
        list
      ]);
      statements.push([`DELETE FROM staff_rank_servers WHERE steam_id IN (SELECT value ->> 'steam_id' FROM json_each(?2)) AND ${active}`, serverId, list]);
      statements.push([
        `INSERT INTO staff_rank_servers (steam_id, server_id)
         SELECT s.value ->> 'steam_id', r.value FROM json_each(?2) s, json_each(s.value, '$.servers') r WHERE ${active}`,
        serverId,
        list
      ]);
    }
    if (plan.profile) {
      const { name, address, gamemode, remote_enabled, abilities, version, format } = plan.profile;
      statements.push([
        `UPDATE servers SET seq = ${number(String(serverAt))}, name = ?2, address = ?3, gamemode = ?4, remote_enabled = ?5, abilities = ?6, version = ?7, format = ?8,
           enabled_modules = CASE WHEN ?5 = 1 THEN enabled_modules END, online_players = CASE WHEN ?5 = 1 THEN online_players END, maps = CASE WHEN ?5 = 1 THEN maps END
         WHERE server_id = ?1 AND status = 'active'`,
        serverId,
        name,
        address,
        gamemode,
        remote_enabled ? 1 : 0,
        JSON.stringify(abilities),
        version,
        format
      ]);
    }
    if (plan.rank_permissions) {
      statements.push([
        `INSERT INTO network_config (key, value) SELECT 'rank_permissions', ?2 WHERE ${active} ON CONFLICT (key) DO UPDATE SET value = excluded.value`,
        serverId,
        JSON.stringify(plan.rank_permissions)
      ]);
      statements.push([`UPDATE network_config SET value = ${SEQ} WHERE key = 'config_seq' AND ${active}`, serverId]);
    }
    if (plan.audit.length) statements.push([`${insertAudit(number(`${auditFrom} + key`))} FROM json_each(?2) WHERE ${active} ON CONFLICT (id) DO NOTHING`, serverId, JSON.stringify(plan.audit)]);
    const [numbered] = await this.#db.batch(statements);
    return numbered.changes === 1;
  }
  async savePiece(serverId, upload, index, text2) {
    await this.#db.batch([
      ["DELETE FROM pieces WHERE server_id = ?1 AND upload < ?2", serverId, upload],
      ["INSERT OR REPLACE INTO pieces (server_id, upload, piece, body) VALUES (?1, ?2, ?3, ?4)", serverId, upload, index, text2]
    ]);
  }
  async readPieces(serverId, upload, count) {
    if (count === 0) return [];
    const rows2 = await this.#db.all(["SELECT body FROM pieces WHERE server_id = ?1 AND upload = ?2 AND piece < ?3 ORDER BY piece", serverId, upload, count]);
    return rows2.length === count ? rows2.map((row) => String(row.body)) : null;
  }
  async dropPieces(serverId, upload) {
    await this.#db.batch([["DELETE FROM pieces WHERE server_id = ?1 AND upload <= ?2", serverId, upload]]);
  }
  async touch(serverId, live, details, beatAt, now) {
    const values = [serverId, beatAt, now, live.player_count, live.max_players, live.current_map, live.started_at, live.tickrate, live.avg_frame_ms, live.poll_ms];
    let more = "";
    if (details !== void 0) {
      more = ", enabled_modules = ?11, online_players = ?12, maps = ?13";
      values.push(...details === null ? [null, null, null] : [JSON.stringify(details.modules), JSON.stringify(details.players), JSON.stringify(details.maps)]);
    }
    await this.#db.batch([
      [
        `UPDATE servers SET beat_at = ?2, last_seen_at = ?3, player_count = ?4, max_players = ?5, current_map = ?6, started_at = ?7, tickrate = ?8,
           avg_frame_ms = ?9, poll_ms = ?10${more} WHERE server_id = ?1 AND beat_at < ?2`,
        ...values
      ]
    ]);
  }
  async count(day, requests) {
    await this.#db.batch([
      ["INSERT INTO daily_usage (utc_date, request_count) VALUES (?1, ?2) ON CONFLICT (utc_date) DO UPDATE SET request_count = request_count + excluded.request_count", day, requests]
    ]);
  }
  async configure(change, audit) {
    const unused = "NOT EXISTS (SELECT 1 FROM audit_log WHERE id = ?1)";
    const results = await this.#db.batch([
      [`UPDATE network_config SET value = value + 1 WHERE key = 'seq' AND ${unused}`, audit.id],
      [`INSERT INTO network_config (key, value) SELECT value ->> 0, value ->> 1 FROM json_each(?2) WHERE ${unused} ON CONFLICT (key) DO UPDATE SET value = excluded.value`, audit.id, configRows(change)],
      [`UPDATE network_config SET value = ${SEQ} WHERE key = 'config_seq' AND ${unused}`, audit.id],
      [`${insertAudit(SEQ)} FROM json_each(?2) WHERE ${unused}`, audit.id, JSON.stringify([audit])]
    ]);
    return results[0].changes === 1;
  }
  async revokeServer(serverId, since, audit, now) {
    const go = "EXISTS (SELECT 1 FROM servers WHERE server_id = ?1 AND status = 'active') AND NOT EXISTS (SELECT 1 FROM audit_log WHERE id = ?2)";
    const undone = `SELECT id, ROW_NUMBER() OVER (ORDER BY seq DESC) AS n FROM punishments WHERE origin_server_id = ?1 AND revoked = 0 AND received_at >= ?3`;
    const from = since ?? Number.MAX_SAFE_INTEGER;
    const both = "(origin_server_id = ?1 OR target_server_id = ?1)";
    const results = await this.#db.batch([
      [`UPDATE network_config SET value = value + 2 + (SELECT COUNT(*) FROM (${undone})) WHERE key = 'seq' AND ${go}`, serverId, audit.id, from],
      [
        `UPDATE punishments SET revoked = 1, revoked_by = ?4, revoke_reason = ?5, updated_at = ?6, seq = ${SEQ} - 1 - r.n
         FROM (${undone}) r WHERE punishments.id = r.id AND ${go}`,
        serverId,
        audit.id,
        from,
        audit.actor_steam_id,
        audit.summary,
        now
      ],
      [
        `UPDATE servers SET inbox = inbox + 1 WHERE ${go} AND server_id IN (
           SELECT origin_server_id FROM remote_sessions WHERE ended = '' AND ${both}
           UNION SELECT origin_server_id FROM remote_commands WHERE completed_at = 0 AND ${both})`,
        serverId,
        audit.id
      ],
      [`UPDATE remote_sessions SET ended = 'The server was removed from the network.' WHERE ended = '' AND ${both} AND ${go}`, serverId, audit.id],
      [
        `UPDATE remote_commands SET status = CASE status WHEN 'running' THEN 'failed' ELSE 'cancelled' END, result_message = 'The server was removed from the network.', completed_at = ?3
         WHERE completed_at = 0 AND ${both} AND ${go}`,
        serverId,
        audit.id,
        now
      ],
      [`UPDATE network_config SET value = '' WHERE key = 'main_server_id' AND value = ?1 AND ${go}`, serverId, audit.id],
      [`UPDATE network_config SET value = value - 1 WHERE key = 'active_servers' AND ${go}`, serverId, audit.id],
      [`UPDATE network_config SET value = ${SEQ} WHERE key = 'config_seq' AND ${go}`, serverId, audit.id],
      [`${insertAudit(SEQ)} FROM json_each(?3) WHERE ${go}`, serverId, audit.id, JSON.stringify([audit])],
      [`UPDATE servers SET status = 'revoked', seq = ${SEQ} - 1 WHERE server_id = ?1 AND status = 'active' AND (SELECT seq FROM audit_log WHERE id = ?2) = ${SEQ}`, serverId, audit.id]
    ]);
    return results[0].changes === 1 ? results[1].changes : false;
  }
  // ---- Signing in with Steam
  async addSignIn(signIn, now) {
    await this.#db.batch([
      ["DELETE FROM sign_ins WHERE expires_at <= ?1", now],
      [
        "INSERT INTO sign_ins (device, purpose, steam_id, detail, response_nonce, expires_at) VALUES (?1, ?2, ?3, ?4, ?5, ?6)",
        signIn.device,
        signIn.purpose,
        signIn.steam_id,
        signIn.detail,
        signIn.response_nonce,
        signIn.expires_at
      ]
    ]);
  }
  async signIn(device, now) {
    const [row] = await this.#db.all(["SELECT * FROM sign_ins WHERE device = ?1 AND expires_at > ?2", device, now]);
    return row ?? null;
  }
  async claimSignIn(device, nonce, now) {
    const [claimed] = await this.#db.batch([
      [
        `UPDATE sign_ins SET response_nonce = ?2 WHERE device = ?1 AND response_nonce = '' AND expires_at > ?3
           AND NOT EXISTS (SELECT 1 FROM sign_ins WHERE response_nonce = ?2)`,
        device,
        nonce,
        now
      ]
    ]);
    return claimed.changes === 1;
  }
  async dropSignIn(device) {
    await this.#db.batch([["DELETE FROM sign_ins WHERE device = ?1", device]]);
  }
  async finishPairing(device, server, audit, now) {
    const go = "EXISTS (SELECT 1 FROM sign_ins WHERE device = ?1 AND purpose = 'pair' AND response_nonce <> '')";
    const results = await this.#db.batch([
      [`UPDATE network_config SET value = value + 2 WHERE key = 'seq' AND ${go}`, device],
      [
        `INSERT INTO servers (server_id, token_hash, token_salt, name, address, status, created_at, seq) SELECT ?2, ?3, ?4, ?5, ?6, 'active', ?7, ${SEQ} - 1 WHERE ${go}`,
        device,
        server.server_id,
        server.token_hash,
        server.token_salt,
        server.name,
        server.address,
        now
      ],
      [`UPDATE network_config SET value = value + 1 WHERE key = 'active_servers' AND ${go}`, device],
      [`UPDATE network_config SET value = ?2 WHERE key = 'main_server_id' AND value = '' AND ${go}`, device, server.server_id],
      [`UPDATE network_config SET value = ${SEQ} WHERE key = 'config_seq' AND ${go}`, device],
      [`${insertAudit(SEQ)} FROM json_each(?2) WHERE ${go}`, device, JSON.stringify([audit])],
      ["DELETE FROM sign_ins WHERE device = ?1 AND purpose = 'pair' AND response_nonce <> ''", device]
    ]);
    return results[results.length - 1].changes === 1;
  }
  async finishSession(device, session, audit, _now) {
    const go = `EXISTS (SELECT 1 FROM sign_ins WHERE device = ?1 AND purpose = 'remote' AND response_nonce <> '')
      AND 2 = (SELECT COUNT(*) FROM servers WHERE status = 'active' AND server_id IN (?2, ?3) AND (server_id = ?2 OR remote_enabled = 1))`;
    const { session_id, steam_id, actor_name, origin_server_id: origin, target_server_id: target } = session;
    const results = await this.#db.batch([
      [`UPDATE remote_sessions SET ended = 'A newer session replaced it.' WHERE ended = '' AND steam_id = ?4 AND origin_server_id = ?2 AND target_server_id = ?3 AND ${go}`, device, origin, target, steam_id],
      [
        `INSERT INTO remote_sessions (session_id, steam_id, actor_name, origin_server_id, target_server_id, created_at, expires_at, last_used_at, window_at, window_count)
         SELECT ?4, ?5, ?6, ?2, ?3, ?7, ?8, ?7, ?7, 0 WHERE ${go}`,
        device,
        origin,
        target,
        session_id,
        steam_id,
        actor_name,
        session.created_at,
        session.expires_at
      ],
      [`UPDATE servers SET inbox = inbox + 1 WHERE server_id = ?2 AND ${go}`, device, origin, target],
      [`UPDATE network_config SET value = value + 1 WHERE key = 'seq' AND ${go}`, device, origin, target],
      [`${insertAudit(SEQ)} FROM json_each(?4) WHERE ${go}`, device, origin, target, JSON.stringify([audit])],
      ["DELETE FROM sign_ins WHERE device = ?1 AND purpose = 'remote' AND response_nonce <> ''", device]
    ]);
    return results[1].changes === 1;
  }
  // ---- Remote management
  async look(view, enough, now) {
    const { view_id, origin_server_id, target_server_id, steam_id, sections, until } = view;
    const [old] = await this.#db.all(["SELECT sections, until FROM views WHERE view_id = ?1 AND origin_server_id = ?2 AND target_server_id = ?3 AND steam_id = ?4", view_id, origin_server_id, target_server_id, steam_id]);
    if (old && old.sections === sections && Number(old.until) >= enough) return;
    const fresh = !old || Number(old.until) <= now || old.sections !== sections;
    await this.#db.batch([
      ["DELETE FROM view_mail WHERE view_id IN (SELECT view_id FROM views WHERE until <= ?1)", now],
      ["DELETE FROM views WHERE until <= ?1", now],
      [
        `INSERT INTO views (${VIEW_COLUMNS}) VALUES (?1, ?2, ?3, ?4, ?5, ?6)
         ON CONFLICT (view_id) DO UPDATE SET sections = excluded.sections, until = excluded.until
         WHERE origin_server_id = excluded.origin_server_id AND target_server_id = excluded.target_server_id AND steam_id = excluded.steam_id`,
        view_id,
        origin_server_id,
        target_server_id,
        steam_id,
        sections,
        until
      ],
      ["UPDATE servers SET viewed_until = MAX(viewed_until, ?2), inbox = inbox + ?3 WHERE server_id = ?1", target_server_id, until, fresh ? 1 : 0]
    ]);
  }
  async closeView(viewId, originId) {
    await this.#db.batch([
      ["DELETE FROM view_mail WHERE view_id IN (SELECT view_id FROM views WHERE view_id = ?1 AND origin_server_id = ?2)", viewId, originId],
      ["UPDATE servers SET inbox = inbox + 1 WHERE server_id IN (SELECT target_server_id FROM views WHERE view_id = ?1 AND origin_server_id = ?2)", viewId, originId],
      ["DELETE FROM views WHERE view_id = ?1 AND origin_server_id = ?2", viewId, originId]
    ]);
  }
  async post(viewId, from, to, body2, now) {
    const [counter, sender, receiver] = to === "target" ? ["to_target", "origin_server_id", "target_server_id"] : ["to_viewer", "target_server_id", "origin_server_id"];
    const open = `FROM views WHERE view_id = ?1 AND ${sender} = ?2 AND until > ?3`;
    const results = await this.#db.batch([
      [`UPDATE views SET ${counter} = ${counter} + 1 WHERE view_id = ?1 AND ${sender} = ?2 AND until > ?3`, viewId, from, now],
      [`INSERT INTO view_mail (view_id, side, number, body) SELECT view_id, ?4, ${counter}, ?5 ${open}`, viewId, from, now, to, body2],
      [`UPDATE servers SET inbox = inbox + 1 WHERE server_id IN (SELECT ${receiver} ${open})`, viewId, from, now]
    ]);
    return results[0].changes === 1;
  }
  async collect(viewId, side, serverId, got) {
    const mine = `view_id IN (SELECT view_id FROM views WHERE view_id = ?1 AND ${side === "target" ? "target_server_id" : "origin_server_id"} = ?2) AND side = ?3`;
    const rows2 = await this.#db.all([`SELECT view_id, number, body FROM view_mail WHERE ${mine} ORDER BY number`, viewId, serverId, side]);
    if (rows2.some((row) => row.number <= got)) await this.#db.batch([[`DELETE FROM view_mail WHERE ${mine} AND number <= ?4`, viewId, serverId, side, got]]);
    return rows2.filter((row) => row.number > got);
  }
  async session(sessionId) {
    const [row] = await this.#db.all(["SELECT * FROM remote_sessions WHERE session_id = ?1", sessionId]);
    return row ?? null;
  }
  async sessions(now) {
    return await this.#db.all(["SELECT * FROM remote_sessions WHERE ended = '' AND expires_at > ?1 ORDER BY created_at DESC", now]);
  }
  async endSessions(which, why, now) {
    const fields = Object.entries(which).filter(([, value]) => value !== void 0);
    if (fields.length === 0) return 0;
    const values = fields.map(([, value]) => value);
    const matching = `SELECT session_id FROM remote_sessions WHERE ended = '' AND ${fields.map(([name], i) => `${name} = ?${i + 3}`).join(" AND ")}`;
    const results = await this.#db.batch([
      [
        `UPDATE servers SET inbox = inbox + 1 WHERE ?1 = ?1 AND ?2 = ?2 AND server_id IN (SELECT origin_server_id FROM remote_sessions WHERE session_id IN (${matching}))`,
        why,
        now,
        ...values
      ],
      [
        `UPDATE remote_commands SET status = 'cancelled', result_message = ?1, completed_at = ?2 WHERE status IN ('waiting', 'queued') AND completed_at = 0 AND session_id IN (${matching})`,
        why,
        now,
        ...values
      ],
      [`UPDATE remote_sessions SET ended = ?1 WHERE ?2 = ?2 AND session_id IN (${matching})`, why, now, ...values]
    ]);
    return results[2].changes;
  }
  async queue(command, idleMs, perMinute, now) {
    const c = command;
    const session = "SELECT 1 FROM remote_sessions WHERE session_id = ?2 AND ended = '' AND expires_at > ?3 AND last_used_at + ?4 > ?3 AND origin_server_id = ?5 AND target_server_id = ?6";
    const mine = "EXISTS (SELECT 1 FROM remote_commands WHERE id = ?1 AND created_at = ?2 AND status = ?3)";
    const [inserted, , , found] = await this.#db.batch([
      [
        `INSERT INTO remote_commands (id, target_server_id, origin_server_id, session_id, actor_steam_id, actor_name, action, payload_json, status, created_at, expires_at)
         SELECT ?1, ?6, ?5, ?2, ?8, ?9, ?10, ?11, ?12, ?3, ?13
         WHERE EXISTS (SELECT 1 FROM servers WHERE server_id = ?6 AND status = 'active' AND (remote_enabled = 1 OR ?5 = ?6))
           AND ((?2 = '' AND ?5 = ?6) OR EXISTS (${session} AND NOT (window_at + ${MINUTE_MS} > ?3 AND window_count >= ?7)))
         ON CONFLICT (id) DO NOTHING`,
        c.id,
        c.session_id,
        now,
        idleMs,
        c.origin_server_id,
        c.target_server_id,
        perMinute,
        c.actor_steam_id,
        c.actor_name,
        c.action,
        c.payload_json,
        c.status,
        c.expires_at
      ],
      [
        `UPDATE remote_sessions SET last_used_at = ?2, window_count = CASE WHEN window_at + ${MINUTE_MS} > ?2 THEN window_count + 1 ELSE 1 END,
           window_at = CASE WHEN window_at + ${MINUTE_MS} > ?2 THEN window_at ELSE ?2 END WHERE session_id = ?4 AND ${mine}`,
        c.id,
        now,
        c.status,
        c.session_id
      ],
      [`UPDATE servers SET inbox = inbox + 1 WHERE server_id IN (?4, ?5) AND ${mine}`, c.id, now, c.status, c.origin_server_id, c.target_server_id],
      [
        `SELECT EXISTS (SELECT 1 FROM remote_commands WHERE id = ?1) AS known, EXISTS (${session} AND window_at + ${MINUTE_MS} > ?3 AND window_count >= ?7) AS full`,
        c.id,
        c.session_id,
        now,
        idleMs,
        c.origin_server_id,
        c.target_server_id,
        perMinute
      ]
    ]);
    if (inserted.changes === 1) return "ok";
    if (found.rows[0].known === 1) return "again";
    return found.rows[0].full === 1 ? "limit" : "closed";
  }
  async command(id) {
    const [row] = await this.#db.all(["SELECT * FROM remote_commands WHERE id = ?1", id]);
    return row ?? null;
  }
  async confirm(id, expiresAt, now) {
    const results = await this.#db.batch([
      [
        `UPDATE servers SET inbox = inbox + 1 WHERE server_id IN (SELECT origin_server_id FROM remote_commands WHERE id = ?1 AND status = 'waiting' AND expires_at > ?2
           UNION SELECT target_server_id FROM remote_commands WHERE id = ?1 AND status = 'waiting' AND expires_at > ?2)`,
        id,
        now
      ],
      ["UPDATE remote_commands SET status = 'queued', expires_at = ?3 WHERE id = ?1 AND status = 'waiting' AND expires_at > ?2", id, now, expiresAt]
    ]);
    return results[1].changes === 1;
  }
  async advance(id, from, to, message, expiresAt, boot, now) {
    const open = to === "waiting" || to === "queued" || to === "running";
    const states = JSON.stringify(from);
    const movable = "FROM remote_commands WHERE id = ?1 AND status IN (SELECT value FROM json_each(?2))";
    const results = await this.#db.batch([
      [
        `UPDATE servers SET inbox = inbox + 1 WHERE server_id IN (SELECT origin_server_id ${movable}${to === "running" ? "" : ` UNION SELECT target_server_id ${movable}`})`,
        id,
        states
      ],
      [
        `UPDATE remote_commands SET status = ?3, result_message = ?4, expires_at = CASE WHEN ?5 > 0 THEN ?5 ELSE expires_at END, boot = ?6, completed_at = ?7
         WHERE id = ?1 AND status IN (SELECT value FROM json_each(?2))`,
        id,
        states,
        to,
        message,
        expiresAt,
        boot,
        open ? 0 : now
      ]
    ]);
    return results[1].changes === 1;
  }
  async expireCommands(now, failure) {
    const due = "FROM remote_commands WHERE completed_at = 0 AND expires_at <= ?1";
    const results = await this.#db.batch([
      [`UPDATE servers SET inbox = inbox + 1 WHERE server_id IN (SELECT origin_server_id ${due} UNION SELECT target_server_id ${due})`, now],
      [
        `UPDATE remote_commands SET completed_at = ?1, result_message = CASE status WHEN 'running' THEN ?2 WHEN 'waiting' THEN 'It wasn''t confirmed in time.' ELSE 'The server didn''t check in in time.' END,
           status = CASE status WHEN 'running' THEN 'failed' ELSE 'expired' END WHERE completed_at = 0 AND expires_at <= ?1`,
        now,
        failure
      ]
    ]);
    return results[1].changes;
  }
  async cancelFor(serverId, message, now) {
    const open = "FROM remote_commands WHERE completed_at = 0 AND status IN ('waiting', 'queued') AND target_server_id = ?1 AND origin_server_id <> ?1";
    const results = await this.#db.batch([
      [`UPDATE servers SET inbox = inbox + 1 WHERE server_id IN (SELECT origin_server_id ${open})`, serverId],
      [`UPDATE remote_commands SET status = 'cancelled', result_message = ?2, completed_at = ?3 WHERE id IN (SELECT id ${open})`, serverId, message, now]
    ]);
    return results[1].changes;
  }
  async inbox(serverId, now) {
    const [run, sent, sessions, views, mail] = await this.#db.batch([
      ["SELECT * FROM remote_commands WHERE completed_at = 0 AND target_server_id = ?1 AND status IN ('queued', 'running') AND expires_at > ?2 ORDER BY created_at, id", serverId, now],
      ["SELECT * FROM remote_commands WHERE (completed_at = 0 OR completed_at > ?2) AND origin_server_id = ?1 ORDER BY created_at, id", serverId, now - SENT_KEPT_MS],
      ["SELECT * FROM remote_sessions WHERE ended = '' AND expires_at > ?2 AND origin_server_id = ?1", serverId, now],
      [`SELECT ${VIEW_COLUMNS} FROM views WHERE target_server_id = ?1 AND until > ?2 ORDER BY view_id`, serverId, now],
      ["SELECT m.view_id, m.number, m.body FROM view_mail m JOIN views v ON v.view_id = m.view_id WHERE v.target_server_id = ?1 AND v.until > ?2 AND m.side = 'target' ORDER BY m.view_id, m.number", serverId, now]
    ]);
    const watching = { views: views.rows, mail: mail.rows };
    return { ...watching, run: run.rows, sent: sent.rows, sessions: sessions.rows };
  }
  async openCommands() {
    return await this.#db.all(["SELECT * FROM remote_commands WHERE completed_at = 0 ORDER BY created_at DESC, id"]);
  }
};
var AUDIT_COLUMNS = ["id", "action", "actor_steam_id", "actor_name", "origin_server_id", "target_steam_id", "summary", "created_at"];
var insertAudit = (seq) => `INSERT INTO audit_log (seq, ${AUDIT_COLUMNS.join(", ")}) SELECT ${seq}, ${AUDIT_COLUMNS.map((c) => `value ->> '${c}'`).join(", ")}`;
function configRows(values) {
  return JSON.stringify(Object.entries(values).map(([key, value]) => [key, JSON_KEYS.has(key) ? JSON.stringify(value) : typeof value === "boolean" ? Number(value) : value]));
}

// worker/d1.ts
function openD1(db) {
  const prepare = ([sql, ...values]) => db.prepare(sql).bind(...values);
  return new SqlStore("Cloudflare D1", {
    all: async (statement) => (await prepare(statement).all()).results,
    batch: async (statements) => (await db.batch(statements.map(prepare))).map(({ results, meta }) => ({ rows: results, changes: meta.changes }))
  });
}

// worker/index.ts
var network = null;
var index_default = {
  fetch(request, env) {
    network ??= createNetwork({
      store: openD1(env.DB),
      secrets: { ownerSteamId: env.OWNER_STEAM_ID ?? "", pairingSecret: env.PAIRING_SECRET ?? "", tokenSecret: env.TOKEN_SECRET ?? "" },
      mode: "cf_free",
      base: (asked) => env.PUBLIC_URL?.replace(/\/+$/, "") || new URL(asked.url).origin
    });
    return network(request);
  }
};
export {
  index_default as default
};
