// The Store in SQL, for databases that speak SQLite's dialect. D1 (worker/d1.ts) and a local file
// (selfhosted/sqlite.ts) are each an adapter: they add only how statements reach their database. SQLite runs one write
// at a time, so counting network_config.seq up inside the transaction makes the numbers visible in order.
//
// A transaction can't look at a result half way (D1 has only batches), so every statement repeats the condition the
// whole change depends on, and the change count of one of them says whether it happened.

import type {
  Audit,
  Changes,
  Command,
  CommandStatus,
  Config,
  Glance,
  Inbox,
  Mail,
  Side,
  View,
  ListedServer,
  NewServer,
  Plan,
  Pulse,
  Punishment,
  Server,
  ServerDetails,
  ServerLive,
  Session,
  SignIn,
  Staff,
  Store,
} from "../src/adapter.ts";

export type Value = string | number | null;
export type Row = Record<string, Value>;
export type Statement = [sql: string, ...values: Value[]];

export interface Driver {
  all(statement: Statement): Promise<Row[]>;
  /** All statements in one transaction: the rows each returned and how many it changed. */
  batch(statements: Statement[]): Promise<{ rows: Row[]; changes: number }[]>;
}

const SEQ = "(SELECT value FROM network_config WHERE key = 'seq')";
const SENT_KEPT_MS = 600_000;
const MINUTE_MS = 60_000;
const LIVE_COLUMNS = `server_id, name, address, token_hash, token_salt, status, player_count, last_seen_at, created_at, seq, gamemode,
  current_map, max_players, started_at, tickrate, avg_frame_ms, poll_ms, beat_at, inbox, viewed_until, punishment_count, remote_enabled, abilities, version, format`;
const STAFF = `SELECT s.*, (SELECT json_group_array(r.server_id) FROM staff_rank_servers r WHERE r.steam_id = s.steam_id) AS servers FROM staff_ranks s`;
const IN_FORCE = "revoked = 0 AND (expires_at = 0 OR expires_at > ?1)";
const VIEW_COLUMNS = "view_id, origin_server_id, target_server_id, steam_id, sections, until";
const JSON_KEYS = new Set(["rank_permissions"]);

const toServer = (row: Row): Server => ({ ...(row as unknown as Server), remote_enabled: row.remote_enabled === 1, abilities: JSON.parse(String(row.abilities)) });
const toListed = (row: Row): ListedServer => {
  const { enabled_modules, online_players, maps, ...rest } = row;
  const details: ServerDetails | null =
    enabled_modules === null ? null : { modules: JSON.parse(String(enabled_modules)), players: JSON.parse(String(online_players)), maps: JSON.parse(String(maps)) };
  return { ...toServer(rest), details };
};
const toPunishment = (row: Row): Punishment => ({ ...(row as unknown as Punishment), revoked: row.revoked === 1 });
const toStaff = (row: Row): Staff => ({ ...(row as unknown as Staff), servers: JSON.parse(String(row.servers)) });

export class SqlStore implements Store {
  readonly name: string;
  readonly #db: Driver;

  constructor(name: string, driver: Driver) {
    this.name = name;
    this.#db = driver;
  }

  // ---- Reading

  async glance(serverId: string, day: string): Promise<Glance> {
    const [row] = await this.#db.all([
      `SELECT ${SEQ} AS store_seq, (SELECT request_count FROM daily_usage WHERE utc_date = ?2) AS used, ${LIVE_COLUMNS}
       FROM (SELECT 1) LEFT JOIN servers ON server_id = ?1`,
      serverId,
      day,
    ]);
    const { store_seq, used, ...server } = row;
    return { server: server.server_id === null ? null : toServer(server), seq: Number(store_seq), used: Number(used ?? 0) };
  }

  async pulse(serverId: string, watched: string): Promise<Pulse> {
    const [row] = await this.#db.all([
      `SELECT ${SEQ} AS seq, inbox, status, (SELECT last_seen_at FROM servers WHERE server_id = NULLIF(?2, '')) AS watched
       FROM (SELECT 1) LEFT JOIN servers ON server_id = ?1`,
      serverId,
      watched,
    ]);
    return { seq: Number(row.seq), inbox: Number(row.inbox ?? 0), active: row.status === "active", watched: Number(row.watched ?? 0) };
  }

  async signingKey(fresh: string): Promise<string> {
    const [, kept] = await this.#db.batch([
      ["INSERT OR IGNORE INTO network_config (key, value) VALUES ('signing_key', ?1)", fresh],
      ["SELECT value FROM network_config WHERE key = 'signing_key'"],
    ]);
    return String(kept.rows[0].value);
  }

  async config(defaults: Config): Promise<Config> {
    let rows = await this.#db.all(["SELECT key, value FROM network_config"]);
    if (!rows.some((row) => row.key === "host_mode")) {
      const { seq: _seq, ...values } = defaults;
      await this.#db.batch([["INSERT OR IGNORE INTO network_config (key, value) SELECT value ->> 0, value ->> 1 FROM json_each(?1)", configRows(values)]]);
      rows = await this.#db.all(["SELECT key, value FROM network_config"]);
    }
    const at = new Map(rows.map((row) => [String(row.key), row.value]));
    return {
      host_mode: at.get("host_mode") as Config["host_mode"],
      daily_budget: Number(at.get("daily_budget")),
      base_poll_ms: Number(at.get("base_poll_ms")),
      owner_steam_id: String(at.get("owner_steam_id")),
      main_server_id: String(at.get("main_server_id")),
      rank_permissions: JSON.parse(String(at.get("rank_permissions"))),
      confirm_all: Number(at.get("confirm_all")) === 1,
      active_servers: Number(at.get("active_servers")),
      seq: Number(at.get("config_seq")),
    };
  }

  async servers(): Promise<ListedServer[]> {
    return (await this.#db.all([`SELECT ${LIVE_COLUMNS}, NULL AS enabled_modules, NULL AS online_players, NULL AS maps FROM servers ORDER BY created_at, server_id`])).map(toListed);
  }

  async server(serverId: string): Promise<ListedServer | null> {
    const [row] = await this.#db.all(["SELECT * FROM servers WHERE server_id = ?1", serverId]);
    return row ? toListed(row) : null;
  }

  async punishments(ids: string[]): Promise<Punishment[]> {
    return (await this.#db.all(["SELECT * FROM punishments WHERE id IN (SELECT value FROM json_each(?1))", JSON.stringify(ids)])).map(toPunishment);
  }

  async staffMember(steamId: string): Promise<Staff | null> {
    return (await this.staff([steamId]))[0] ?? null;
  }

  async staff(steamIds: string[]): Promise<Staff[]> {
    return (await this.#db.all([`${STAFF} WHERE s.steam_id IN (SELECT value FROM json_each(?1))`, JSON.stringify(steamIds)])).map(toStaff);
  }

  async undoable(serverId: string, since: number): Promise<number> {
    const [row] = await this.#db.all(["SELECT COUNT(*) AS n FROM punishments WHERE origin_server_id = ?1 AND revoked = 0 AND received_at >= ?2", serverId, since]);
    return Number(row.n);
  }

  async applied(ids: string[]): Promise<string[]> {
    return (await this.#db.all(["SELECT id FROM audit_log WHERE id IN (SELECT value FROM json_each(?1))", JSON.stringify(ids)])).map((row) => String(row.id));
  }

  async history(steamId: string, most: number): Promise<Punishment[]> {
    return (await this.#db.all(["SELECT * FROM punishments WHERE target_steam_id = ?1 ORDER BY created_at DESC, seq DESC LIMIT ?2", steamId, most])).map(toPunishment);
  }

  async changes(after: number, most: number): Promise<Changes> {
    const range = "seq > ?1 ORDER BY seq LIMIT ?2";
    const [head, punishments, staff, servers, audit] = await this.#db.batch([
      [`SELECT ${SEQ} AS seq`],
      [`SELECT * FROM punishments WHERE ${range}`, after, most + 1],
      [`${STAFF} WHERE s.${range.replace("BY seq", "BY s.seq")}`, after, most + 1],
      [`SELECT ${LIVE_COLUMNS} FROM servers WHERE ${range}`, after, most + 1],
      [`SELECT * FROM audit_log WHERE ${range}`, after, most + 1],
    ]);
    const tables = [punishments, staff, servers, audit];
    const numbers = tables.flatMap((table) => table.rows.map((row) => Number(row.seq))).sort((a, b) => a - b);
    const more = numbers.length > most;
    const cursor = more ? numbers[most - 1] : Number(head.rows[0].seq);
    const within = (table: { rows: Row[] }) => table.rows.filter((row) => Number(row.seq) <= cursor);
    return {
      cursor,
      more,
      punishments: within(punishments).map(toPunishment),
      staff: within(staff).map(toStaff),
      servers: within(servers).map(toServer),
      audit: within(audit) as unknown as Audit[],
    };
  }

  async loadPlan(now: number, size: number): Promise<{ seq: number; marks: number[] }> {
    const [head, marks] = await this.#db.batch([
      [`SELECT ${SEQ} AS seq`],
      [
        `SELECT seq FROM (SELECT seq, ROW_NUMBER() OVER (ORDER BY seq) AS n, COUNT(*) OVER () AS total FROM punishments WHERE ${IN_FORCE})
         WHERE n % ?2 = 0 AND n < total ORDER BY seq`,
        now,
        size,
      ],
    ]);
    return { seq: Number(head.rows[0].seq), marks: marks.rows.map((row) => Number(row.seq)) };
  }

  async loadPage(after: number, until: number, now: number): Promise<Punishment[]> {
    return (await this.#db.all([`SELECT * FROM punishments WHERE seq > ?2 AND seq <= ?3 AND ${IN_FORCE} ORDER BY seq`, now, after, until])).map(toPunishment);
  }

  async loadStaff(): Promise<Staff[]> {
    return (await this.#db.all([`${STAFF} WHERE s.rank_id <> '' ORDER BY s.seq`])).map(toStaff);
  }

  async loadAudit(most: number): Promise<Audit[]> {
    return (await this.#db.all(["SELECT * FROM audit_log ORDER BY seq DESC LIMIT ?1", most])).reverse() as unknown as Audit[];
  }

  // ---- Changing

  async apply(serverId: string, plan: Plan, now: number): Promise<boolean> {
    // Numbered in this order: punishments, staff, the server, log entries
    const staffFrom = plan.punishments.length;
    const serverAt = staffFrom + plan.staff.length;
    const auditFrom = serverAt + (plan.profile ? 1 : 0);
    const total = auditFrom + plan.audit.length;
    const active = "EXISTS (SELECT 1 FROM servers WHERE server_id = ?1 AND status = 'active')";
    const number = (offset: string) => `${SEQ} - ${total} + ${offset} + 1`;
    const statements: Statement[] = [[`UPDATE network_config SET value = value + ?2 WHERE key = 'seq' AND ${active}`, serverId, total]];

    if (plan.punishments.length) {
      const list = JSON.stringify(plan.punishments);
      statements.push([
        `UPDATE servers SET punishment_count = punishment_count
           + (SELECT COUNT(*) FROM json_each(?2) WHERE value ->> 'origin_server_id' = ?1 AND value ->> 'id' NOT IN (SELECT id FROM punishments))
         WHERE server_id = ?1 AND status = 'active'`,
        serverId,
        list,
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
        list,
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
        list,
      ]);
      statements.push([`DELETE FROM staff_rank_servers WHERE steam_id IN (SELECT value ->> 'steam_id' FROM json_each(?2)) AND ${active}`, serverId, list]);
      statements.push([
        `INSERT INTO staff_rank_servers (steam_id, server_id)
         SELECT s.value ->> 'steam_id', r.value FROM json_each(?2) s, json_each(s.value, '$.servers') r WHERE ${active}`,
        serverId,
        list,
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
        format,
      ]);
    }
    if (plan.rank_permissions) {
      statements.push([
        `INSERT INTO network_config (key, value) SELECT 'rank_permissions', ?2 WHERE ${active} ON CONFLICT (key) DO UPDATE SET value = excluded.value`,
        serverId,
        JSON.stringify(plan.rank_permissions),
      ]);
      statements.push([`UPDATE network_config SET value = ${SEQ} WHERE key = 'config_seq' AND ${active}`, serverId]);
    }
    if (plan.audit.length) statements.push([`${insertAudit(number(`${auditFrom} + key`))} FROM json_each(?2) WHERE ${active} ON CONFLICT (id) DO NOTHING`, serverId, JSON.stringify(plan.audit)]);
    const [numbered] = await this.#db.batch(statements);
    return numbered.changes === 1;
  }

  async savePiece(serverId: string, upload: number, index: number, text: string): Promise<void> {
    await this.#db.batch([
      ["DELETE FROM pieces WHERE server_id = ?1 AND upload < ?2", serverId, upload],
      ["INSERT OR REPLACE INTO pieces (server_id, upload, piece, body) VALUES (?1, ?2, ?3, ?4)", serverId, upload, index, text],
    ]);
  }

  async readPieces(serverId: string, upload: number, count: number): Promise<string[] | null> {
    if (count === 0) return [];
    const rows = await this.#db.all(["SELECT body FROM pieces WHERE server_id = ?1 AND upload = ?2 AND piece < ?3 ORDER BY piece", serverId, upload, count]);
    return rows.length === count ? rows.map((row) => String(row.body)) : null;
  }

  async dropPieces(serverId: string, upload: number): Promise<void> {
    await this.#db.batch([["DELETE FROM pieces WHERE server_id = ?1 AND upload <= ?2", serverId, upload]]);
  }

  async touch(serverId: string, live: ServerLive, details: ServerDetails | null | undefined, beatAt: number, now: number): Promise<void> {
    const values: Value[] = [serverId, beatAt, now, live.player_count, live.max_players, live.current_map, live.started_at, live.tickrate, live.avg_frame_ms, live.poll_ms];
    let more = "";
    if (details !== undefined) {
      more = ", enabled_modules = ?11, online_players = ?12, maps = ?13";
      values.push(...(details === null ? [null, null, null] : [JSON.stringify(details.modules), JSON.stringify(details.players), JSON.stringify(details.maps)]));
    }
    await this.#db.batch([
      [
        `UPDATE servers SET beat_at = ?2, last_seen_at = ?3, player_count = ?4, max_players = ?5, current_map = ?6, started_at = ?7, tickrate = ?8,
           avg_frame_ms = ?9, poll_ms = ?10${more} WHERE server_id = ?1 AND beat_at < ?2`,
        ...values,
      ],
    ]);
  }

  async count(day: string, requests: number): Promise<void> {
    await this.#db.batch([
      ["INSERT INTO daily_usage (utc_date, request_count) VALUES (?1, ?2) ON CONFLICT (utc_date) DO UPDATE SET request_count = request_count + excluded.request_count", day, requests],
    ]);
  }

  async configure(change: Partial<Omit<Config, "seq" | "active_servers">>, audit: Omit<Audit, "seq">): Promise<boolean> {
    const unused = "NOT EXISTS (SELECT 1 FROM audit_log WHERE id = ?1)";
    const results = await this.#db.batch([
      [`UPDATE network_config SET value = value + 1 WHERE key = 'seq' AND ${unused}`, audit.id],
      [`INSERT INTO network_config (key, value) SELECT value ->> 0, value ->> 1 FROM json_each(?2) WHERE ${unused} ON CONFLICT (key) DO UPDATE SET value = excluded.value`, audit.id, configRows(change)],
      [`UPDATE network_config SET value = ${SEQ} WHERE key = 'config_seq' AND ${unused}`, audit.id],
      [`${insertAudit(SEQ)} FROM json_each(?2) WHERE ${unused}`, audit.id, JSON.stringify([audit])],
    ]);
    return results[0].changes === 1;
  }

  async revokeServer(serverId: string, since: number | null, audit: Omit<Audit, "seq">, now: number): Promise<number | false> {
    const go = "EXISTS (SELECT 1 FROM servers WHERE server_id = ?1 AND status = 'active') AND NOT EXISTS (SELECT 1 FROM audit_log WHERE id = ?2)";
    // Numbered downwards from the counter: the log entry, the server, then its punishments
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
        now,
      ],
      [
        `UPDATE servers SET inbox = inbox + 1 WHERE ${go} AND server_id IN (
           SELECT origin_server_id FROM remote_sessions WHERE ended = '' AND ${both}
           UNION SELECT origin_server_id FROM remote_commands WHERE completed_at = 0 AND ${both})`,
        serverId,
        audit.id,
      ],
      [`UPDATE remote_sessions SET ended = 'The server was removed from the network.' WHERE ended = '' AND ${both} AND ${go}`, serverId, audit.id],
      [
        `UPDATE remote_commands SET status = CASE status WHEN 'running' THEN 'failed' ELSE 'cancelled' END, result_message = 'The server was removed from the network.', completed_at = ?3
         WHERE completed_at = 0 AND ${both} AND ${go}`,
        serverId,
        audit.id,
        now,
      ],
      [`UPDATE network_config SET value = '' WHERE key = 'main_server_id' AND value = ?1 AND ${go}`, serverId, audit.id],
      [`UPDATE network_config SET value = value - 1 WHERE key = 'active_servers' AND ${go}`, serverId, audit.id],
      [`UPDATE network_config SET value = ${SEQ} WHERE key = 'config_seq' AND ${go}`, serverId, audit.id],
      [`${insertAudit(SEQ)} FROM json_each(?3) WHERE ${go}`, serverId, audit.id, JSON.stringify([audit])],
      [`UPDATE servers SET status = 'revoked', seq = ${SEQ} - 1 WHERE server_id = ?1 AND status = 'active' AND (SELECT seq FROM audit_log WHERE id = ?2) = ${SEQ}`, serverId, audit.id],
    ]);
    return results[0].changes === 1 ? results[1].changes : false;
  }

  // ---- Signing in with Steam

  async addSignIn(signIn: SignIn, now: number): Promise<void> {
    await this.#db.batch([
      ["DELETE FROM sign_ins WHERE expires_at <= ?1", now],
      [
        "INSERT INTO sign_ins (device, purpose, steam_id, detail, response_nonce, expires_at) VALUES (?1, ?2, ?3, ?4, ?5, ?6)",
        signIn.device,
        signIn.purpose,
        signIn.steam_id,
        signIn.detail,
        signIn.response_nonce,
        signIn.expires_at,
      ],
    ]);
  }

  async signIn(device: string, now: number): Promise<SignIn | null> {
    const [row] = await this.#db.all(["SELECT * FROM sign_ins WHERE device = ?1 AND expires_at > ?2", device, now]);
    return (row as unknown as SignIn) ?? null;
  }

  async claimSignIn(device: string, nonce: string, now: number): Promise<boolean> {
    const [claimed] = await this.#db.batch([
      [
        `UPDATE sign_ins SET response_nonce = ?2 WHERE device = ?1 AND response_nonce = '' AND expires_at > ?3
           AND NOT EXISTS (SELECT 1 FROM sign_ins WHERE response_nonce = ?2)`,
        device,
        nonce,
        now,
      ],
    ]);
    return claimed.changes === 1;
  }

  async dropSignIn(device: string): Promise<void> {
    await this.#db.batch([["DELETE FROM sign_ins WHERE device = ?1", device]]);
  }

  async finishPairing(device: string, server: NewServer, audit: Omit<Audit, "seq">, now: number): Promise<boolean> {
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
        now,
      ],
      [`UPDATE network_config SET value = value + 1 WHERE key = 'active_servers' AND ${go}`, device],
      [`UPDATE network_config SET value = ?2 WHERE key = 'main_server_id' AND value = '' AND ${go}`, device, server.server_id],
      [`UPDATE network_config SET value = ${SEQ} WHERE key = 'config_seq' AND ${go}`, device],
      [`${insertAudit(SEQ)} FROM json_each(?2) WHERE ${go}`, device, JSON.stringify([audit])],
      ["DELETE FROM sign_ins WHERE device = ?1 AND purpose = 'pair' AND response_nonce <> ''", device],
    ]);
    return results[results.length - 1].changes === 1;
  }

  async finishSession(device: string, session: Session, audit: Omit<Audit, "seq">, _now: number): Promise<boolean> {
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
        session.expires_at,
      ],
      [`UPDATE servers SET inbox = inbox + 1 WHERE server_id = ?2 AND ${go}`, device, origin, target],
      [`UPDATE network_config SET value = value + 1 WHERE key = 'seq' AND ${go}`, device, origin, target],
      [`${insertAudit(SEQ)} FROM json_each(?4) WHERE ${go}`, device, origin, target, JSON.stringify([audit])],
      ["DELETE FROM sign_ins WHERE device = ?1 AND purpose = 'remote' AND response_nonce <> ''", device],
    ]);
    return results[1].changes === 1;
  }

  // ---- Remote management

  async look(view: View, enough: number, now: number): Promise<void> {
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
        until,
      ],
      ["UPDATE servers SET viewed_until = MAX(viewed_until, ?2), inbox = inbox + ?3 WHERE server_id = ?1", target_server_id, until, fresh ? 1 : 0],
    ]);
  }

  async closeView(viewId: string, originId: string): Promise<void> {
    await this.#db.batch([
      ["DELETE FROM view_mail WHERE view_id IN (SELECT view_id FROM views WHERE view_id = ?1 AND origin_server_id = ?2)", viewId, originId],
      ["UPDATE servers SET inbox = inbox + 1 WHERE server_id IN (SELECT target_server_id FROM views WHERE view_id = ?1 AND origin_server_id = ?2)", viewId, originId],
      ["DELETE FROM views WHERE view_id = ?1 AND origin_server_id = ?2", viewId, originId],
    ]);
  }

  async post(viewId: string, from: string, to: Side, body: string, now: number): Promise<boolean> {
    // The columns come from this list, never from a request
    const [counter, sender, receiver] = to === "target" ? ["to_target", "origin_server_id", "target_server_id"] : ["to_viewer", "target_server_id", "origin_server_id"];
    const open = `FROM views WHERE view_id = ?1 AND ${sender} = ?2 AND until > ?3`;
    const results = await this.#db.batch([
      [`UPDATE views SET ${counter} = ${counter} + 1 WHERE view_id = ?1 AND ${sender} = ?2 AND until > ?3`, viewId, from, now],
      [`INSERT INTO view_mail (view_id, side, number, body) SELECT view_id, ?4, ${counter}, ?5 ${open}`, viewId, from, now, to, body],
      [`UPDATE servers SET inbox = inbox + 1 WHERE server_id IN (SELECT ${receiver} ${open})`, viewId, from, now],
    ]);
    return results[0].changes === 1;
  }

  async collect(viewId: string, side: Side, serverId: string, got: number): Promise<Mail[]> {
    const mine = `view_id IN (SELECT view_id FROM views WHERE view_id = ?1 AND ${side === "target" ? "target_server_id" : "origin_server_id"} = ?2) AND side = ?3`;
    const rows = (await this.#db.all([`SELECT view_id, number, body FROM view_mail WHERE ${mine} ORDER BY number`, viewId, serverId, side])) as unknown as Mail[];
    if (rows.some((row) => row.number <= got)) await this.#db.batch([[`DELETE FROM view_mail WHERE ${mine} AND number <= ?4`, viewId, serverId, side, got]]);
    return rows.filter((row) => row.number > got);
  }

  async session(sessionId: string): Promise<Session | null> {
    const [row] = await this.#db.all(["SELECT * FROM remote_sessions WHERE session_id = ?1", sessionId]);
    return (row as unknown as Session) ?? null;
  }

  async sessions(now: number): Promise<Session[]> {
    return (await this.#db.all(["SELECT * FROM remote_sessions WHERE ended = '' AND expires_at > ?1 ORDER BY created_at DESC", now])) as unknown as Session[];
  }

  async endSessions(which: { session_id?: string; steam_id?: string; origin_server_id?: string; target_server_id?: string }, why: string, now: number): Promise<number> {
    const fields = Object.entries(which).filter(([, value]) => value !== undefined) as [string, string][];
    if (fields.length === 0) return 0;
    const values = fields.map(([, value]) => value);
    const matching = `SELECT session_id FROM remote_sessions WHERE ended = '' AND ${fields.map(([name], i) => `${name} = ?${i + 3}`).join(" AND ")}`;
    const results = await this.#db.batch([
      [
        `UPDATE servers SET inbox = inbox + 1 WHERE ?1 = ?1 AND ?2 = ?2 AND server_id IN (SELECT origin_server_id FROM remote_sessions WHERE session_id IN (${matching}))`,
        why,
        now,
        ...values,
      ],
      [
        `UPDATE remote_commands SET status = 'cancelled', result_message = ?1, completed_at = ?2 WHERE status IN ('waiting', 'queued') AND completed_at = 0 AND session_id IN (${matching})`,
        why,
        now,
        ...values,
      ],
      [`UPDATE remote_sessions SET ended = ?1 WHERE ?2 = ?2 AND session_id IN (${matching})`, why, now, ...values],
    ]);
    return results[2].changes;
  }

  async queue(command: Command, idleMs: number, perMinute: number, now: number): Promise<"ok" | "again" | "limit" | "closed"> {
    const c = command;
    const session = "SELECT 1 FROM remote_sessions WHERE session_id = ?2 AND ended = '' AND expires_at > ?3 AND last_used_at + ?4 > ?3 AND origin_server_id = ?5 AND target_server_id = ?6";
    // Only the statement that inserted the row made it at this moment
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
        c.expires_at,
      ],
      [
        `UPDATE remote_sessions SET last_used_at = ?2, window_count = CASE WHEN window_at + ${MINUTE_MS} > ?2 THEN window_count + 1 ELSE 1 END,
           window_at = CASE WHEN window_at + ${MINUTE_MS} > ?2 THEN window_at ELSE ?2 END WHERE session_id = ?4 AND ${mine}`,
        c.id,
        now,
        c.status,
        c.session_id,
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
        perMinute,
      ],
    ]);
    if (inserted.changes === 1) return "ok";
    if (found.rows[0].known === 1) return "again";
    return found.rows[0].full === 1 ? "limit" : "closed";
  }

  async command(id: string): Promise<Command | null> {
    const [row] = await this.#db.all(["SELECT * FROM remote_commands WHERE id = ?1", id]);
    return (row as unknown as Command) ?? null;
  }

  async confirm(id: string, expiresAt: number, now: number): Promise<boolean> {
    const results = await this.#db.batch([
      [
        `UPDATE servers SET inbox = inbox + 1 WHERE server_id IN (SELECT origin_server_id FROM remote_commands WHERE id = ?1 AND status = 'waiting' AND expires_at > ?2
           UNION SELECT target_server_id FROM remote_commands WHERE id = ?1 AND status = 'waiting' AND expires_at > ?2)`,
        id,
        now,
      ],
      ["UPDATE remote_commands SET status = 'queued', expires_at = ?3 WHERE id = ?1 AND status = 'waiting' AND expires_at > ?2", id, now, expiresAt],
    ]);
    return results[1].changes === 1;
  }

  async advance(id: string, from: CommandStatus[], to: CommandStatus, message: string, expiresAt: number, boot: number, now: number): Promise<boolean> {
    const open = to === "waiting" || to === "queued" || to === "running";
    const states = JSON.stringify(from);
    const movable = "FROM remote_commands WHERE id = ?1 AND status IN (SELECT value FROM json_each(?2))";
    const results = await this.#db.batch([
      [
        `UPDATE servers SET inbox = inbox + 1 WHERE server_id IN (SELECT origin_server_id ${movable}${to === "running" ? "" : ` UNION SELECT target_server_id ${movable}`})`,
        id,
        states,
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
        open ? 0 : now,
      ],
    ]);
    return results[1].changes === 1;
  }

  async expireCommands(now: number, failure: string): Promise<number> {
    const due = "FROM remote_commands WHERE completed_at = 0 AND expires_at <= ?1";
    const results = await this.#db.batch([
      [`UPDATE servers SET inbox = inbox + 1 WHERE server_id IN (SELECT origin_server_id ${due} UNION SELECT target_server_id ${due})`, now],
      [
        `UPDATE remote_commands SET completed_at = ?1, result_message = CASE status WHEN 'running' THEN ?2 WHEN 'waiting' THEN 'It wasn''t confirmed in time.' ELSE 'The server didn''t check in in time.' END,
           status = CASE status WHEN 'running' THEN 'failed' ELSE 'expired' END WHERE completed_at = 0 AND expires_at <= ?1`,
        now,
        failure,
      ],
    ]);
    return results[1].changes;
  }

  async cancelFor(serverId: string, message: string, now: number): Promise<number> {
    const open = "FROM remote_commands WHERE completed_at = 0 AND status IN ('waiting', 'queued') AND target_server_id = ?1 AND origin_server_id <> ?1";
    const results = await this.#db.batch([
      [`UPDATE servers SET inbox = inbox + 1 WHERE server_id IN (SELECT origin_server_id ${open})`, serverId],
      [`UPDATE remote_commands SET status = 'cancelled', result_message = ?2, completed_at = ?3 WHERE id IN (SELECT id ${open})`, serverId, message, now],
    ]);
    return results[1].changes;
  }

  async inbox(serverId: string, now: number): Promise<Inbox> {
    const [run, sent, sessions, views, mail] = await this.#db.batch([
      ["SELECT * FROM remote_commands WHERE completed_at = 0 AND target_server_id = ?1 AND status IN ('queued', 'running') AND expires_at > ?2 ORDER BY created_at, id", serverId, now],
      ["SELECT * FROM remote_commands WHERE (completed_at = 0 OR completed_at > ?2) AND origin_server_id = ?1 ORDER BY created_at, id", serverId, now - SENT_KEPT_MS],
      ["SELECT * FROM remote_sessions WHERE ended = '' AND expires_at > ?2 AND origin_server_id = ?1", serverId, now],
      [`SELECT ${VIEW_COLUMNS} FROM views WHERE target_server_id = ?1 AND until > ?2 ORDER BY view_id`, serverId, now],
      ["SELECT m.view_id, m.number, m.body FROM view_mail m JOIN views v ON v.view_id = m.view_id WHERE v.target_server_id = ?1 AND v.until > ?2 AND m.side = 'target' ORDER BY m.view_id, m.number", serverId, now],
    ]);
    const watching = { views: views.rows as unknown as View[], mail: mail.rows as unknown as Mail[] };
    return { ...watching, run: run.rows as unknown as Command[], sent: sent.rows as unknown as Command[], sessions: sessions.rows as unknown as Session[] };
  }

  async openCommands(): Promise<Command[]> {
    return (await this.#db.all(["SELECT * FROM remote_commands WHERE completed_at = 0 ORDER BY created_at DESC, id"])) as unknown as Command[];
  }
}

const AUDIT_COLUMNS = ["id", "action", "actor_steam_id", "actor_name", "origin_server_id", "target_steam_id", "summary", "created_at"];
const insertAudit = (seq: string) => `INSERT INTO audit_log (seq, ${AUDIT_COLUMNS.join(", ")}) SELECT ${seq}, ${AUDIT_COLUMNS.map((c) => `value ->> '${c}'`).join(", ")}`;

/** Settings as a JSON list of [key, value], with lists and switches as text and numbers. */
function configRows(values: Record<string, unknown>): string {
  return JSON.stringify(Object.entries(values).map(([key, value]) => [key, JSON_KEYS.has(key) ? JSON.stringify(value) : typeof value === "boolean" ? Number(value) : value]));
}
