// A Store without a database: plain objects. It proves that the API needs nothing of SQL, and it is the shortest example of
// an adapter. JavaScript runs one method body at a time and no change below awaits half way, so every change is atomic.

import type {
  Audit,
  Changes,
  Command,
  CommandStatus,
  Config,
  Glance,
  Inbox,
  ListedServer,
  Mail,
  NewServer,
  Plan,
  Pulse,
  Punishment,
  Server,
  ServerDetails,
  ServerLive,
  Session,
  Side,
  SignIn,
  Staff,
  Store,
  View,
} from "../src/adapter.ts";

const copy = <T>(value: T): T => structuredClone(value);
const isOpen = (command: Command) => command.completed_at === 0;

export class MemoryStore implements Store {
  readonly name = "Memory";
  #seq = 0;
  #key = "";
  #config: Config | null = null;
  #servers = new Map<string, ListedServer>();
  #punishments = new Map<string, Punishment>();
  #staff = new Map<string, Staff>();
  #audit = new Map<string, Audit>();
  #usage = new Map<string, number>();
  #pieces = new Map<string, Map<number, string>>();
  #signIns = new Map<string, SignIn>();
  #sessions = new Map<string, Session>();
  #commands = new Map<string, Command>();
  #views = new Map<string, View & { sent: Record<Side, number>; mail: Record<Side, Mail[]> }>();

  #active(serverId: string): ListedServer | null {
    const server = this.#servers.get(serverId);
    return server?.status === "active" ? server : null;
  }
  #raise(...serverIds: string[]): void {
    for (const id of new Set(serverIds)) {
      const server = this.#servers.get(id);
      if (server) server.inbox++;
    }
  }
  #log(entry: Omit<Audit, "seq">): void {
    if (!this.#audit.has(entry.id)) this.#audit.set(entry.id, { ...copy(entry), seq: ++this.#seq });
  }
  #inForce(p: Punishment, now: number): boolean {
    return !p.revoked && (p.expires_at === 0 || p.expires_at > now);
  }
  #light(server: ListedServer): Server {
    const { details: _details, ...rest } = server;
    return copy(rest);
  }

  async glance(serverId: string, day: string): Promise<Glance> {
    const server = this.#servers.get(serverId);
    return { server: server ? this.#light(server) : null, seq: this.#seq, used: this.#usage.get(day) ?? 0 };
  }
  async pulse(serverId: string, watched: string): Promise<Pulse> {
    const server = this.#servers.get(serverId);
    return { seq: this.#seq, inbox: server?.inbox ?? 0, active: server?.status === "active", watched: this.#servers.get(watched)?.last_seen_at ?? 0 };
  }
  async signingKey(fresh: string): Promise<string> {
    return (this.#key ||= fresh);
  }
  async config(defaults: Config): Promise<Config> {
    this.#config ??= copy(defaults);
    return copy(this.#config);
  }
  async servers(): Promise<ListedServer[]> {
    return copy([...this.#servers.values()].map((server) => ({ ...server, details: null })));
  }
  async server(serverId: string): Promise<ListedServer | null> {
    return copy(this.#servers.get(serverId) ?? null);
  }
  async punishments(ids: string[]): Promise<Punishment[]> {
    return copy([...this.#punishments.values()].filter((p) => ids.includes(p.id)));
  }
  async staffMember(steamId: string): Promise<Staff | null> {
    return copy(this.#staff.get(steamId) ?? null);
  }
  async staff(steamIds: string[]): Promise<Staff[]> {
    return copy([...this.#staff.values()].filter((s) => steamIds.includes(s.steam_id)));
  }
  async undoable(serverId: string, since: number): Promise<number> {
    return [...this.#punishments.values()].filter((p) => p.origin_server_id === serverId && !p.revoked && p.received_at >= since).length;
  }
  async applied(ids: string[]): Promise<string[]> {
    return ids.filter((id) => this.#audit.has(id));
  }
  async history(steamId: string, most: number): Promise<Punishment[]> {
    const found = [...this.#punishments.values()].filter((p) => p.target_steam_id === steamId);
    return copy(found.sort((a, b) => b.created_at - a.created_at || b.seq - a.seq).slice(0, most));
  }

  async changes(after: number, most: number): Promise<Changes> {
    const later = <T extends { seq: number }>(rows: Iterable<T>) => [...rows].filter((row) => row.seq > after).sort((a, b) => a.seq - b.seq);
    const punishments = later(this.#punishments.values());
    const staff = later(this.#staff.values());
    const servers = later(this.#servers.values());
    const audit = later(this.#audit.values());
    const numbers = [punishments, staff, servers, audit].flatMap((rows) => rows.map((row) => row.seq)).sort((a, b) => a - b);
    const more = numbers.length > most;
    const cursor = more ? numbers[most - 1] : this.#seq;
    const within = <T extends { seq: number }>(rows: T[]) => copy(rows.filter((row) => row.seq <= cursor));
    return { cursor, more, punishments: within(punishments), staff: within(staff), servers: within(servers).map((s) => this.#light(s)), audit: within(audit) };
  }

  async loadPlan(now: number, size: number): Promise<{ seq: number; marks: number[] }> {
    const numbers = [...this.#punishments.values()].filter((p) => this.#inForce(p, now)).map((p) => p.seq).sort((a, b) => a - b);
    return { seq: this.#seq, marks: numbers.filter((_, i) => (i + 1) % size === 0 && i + 1 < numbers.length) };
  }
  async loadPage(after: number, until: number, now: number): Promise<Punishment[]> {
    return copy([...this.#punishments.values()].filter((p) => p.seq > after && p.seq <= until && this.#inForce(p, now)).sort((a, b) => a.seq - b.seq));
  }
  async loadStaff(): Promise<Staff[]> {
    return copy([...this.#staff.values()].filter((s) => s.rank_id !== "").sort((a, b) => a.seq - b.seq));
  }
  async loadAudit(most: number): Promise<Audit[]> {
    return copy([...this.#audit.values()].sort((a, b) => a.seq - b.seq).slice(-most));
  }

  async apply(serverId: string, plan: Plan): Promise<boolean> {
    const server = this.#active(serverId);
    if (!server) return false;
    for (const next of copy(plan.punishments)) {
      const old = this.#punishments.get(next.id);
      if (!old && next.origin_server_id === serverId) server.punishment_count++;
      const revoked = old?.revoked ? { revoked: true, revoked_by: old.revoked_by, revoke_reason: old.revoke_reason } : {};
      this.#punishments.set(next.id, { ...next, ...revoked, seq: ++this.#seq });
    }
    for (const member of copy(plan.staff)) this.#staff.set(member.steam_id, { ...member, seq: ++this.#seq });
    if (plan.profile) {
      Object.assign(server, copy(plan.profile), { seq: ++this.#seq });
      if (!plan.profile.remote_enabled) server.details = null;
    }
    for (const entry of plan.audit) this.#log(entry);
    if (plan.rank_permissions && this.#config) Object.assign(this.#config, { rank_permissions: copy(plan.rank_permissions), seq: this.#seq });
    return true;
  }

  async savePiece(serverId: string, upload: number, index: number, text: string): Promise<void> {
    for (const key of this.#pieces.keys()) if (key.startsWith(`${serverId}|`) && Number(key.split("|")[1]) < upload) this.#pieces.delete(key);
    const key = `${serverId}|${upload}`;
    if (!this.#pieces.has(key)) this.#pieces.set(key, new Map());
    this.#pieces.get(key)!.set(index, text);
  }
  async readPieces(serverId: string, upload: number, count: number): Promise<string[] | null> {
    const pieces = Array.from({ length: count }, (_, i) => this.#pieces.get(`${serverId}|${upload}`)?.get(i));
    return pieces.includes(undefined) ? null : (pieces as string[]);
  }
  async dropPieces(serverId: string, upload: number): Promise<void> {
    this.#pieces.delete(`${serverId}|${upload}`);
  }

  async touch(serverId: string, live: ServerLive, details: ServerDetails | null | undefined, beatAt: number, now: number): Promise<void> {
    const server = this.#servers.get(serverId);
    if (!server || server.beat_at >= beatAt) return;
    Object.assign(server, copy(live), { beat_at: beatAt, last_seen_at: now });
    if (details !== undefined) server.details = copy(details);
  }
  async count(day: string, requests: number): Promise<void> {
    this.#usage.set(day, (this.#usage.get(day) ?? 0) + requests);
  }
  async configure(change: Partial<Omit<Config, "seq" | "active_servers">>, audit: Omit<Audit, "seq">): Promise<boolean> {
    if (this.#audit.has(audit.id) || !this.#config) return false;
    this.#log(audit);
    Object.assign(this.#config, copy(change), { seq: this.#seq });
    return true;
  }

  async revokeServer(serverId: string, since: number | null, audit: Omit<Audit, "seq">, now: number): Promise<number | false> {
    const server = this.#active(serverId);
    if (!server || this.#audit.has(audit.id)) return false;
    let undone = 0;
    for (const p of this.#punishments.values()) {
      if (since === null || p.origin_server_id !== serverId || p.revoked || p.received_at < since) continue;
      Object.assign(p, { revoked: true, revoked_by: audit.actor_steam_id, revoke_reason: audit.summary, updated_at: now, seq: ++this.#seq });
      undone++;
    }
    const why = "The server was removed from the network.";
    const both = (row: { origin_server_id: string; target_server_id: string }) => row.origin_server_id === serverId || row.target_server_id === serverId;
    for (const session of this.#sessions.values()) if (session.ended === "" && both(session)) Object.assign(session, { ended: why }), this.#raise(session.origin_server_id);
    for (const command of this.#commands.values()) {
      if (!isOpen(command) || !both(command)) continue;
      Object.assign(command, { status: command.status === "running" ? "failed" : "cancelled", result_message: why, completed_at: now });
      this.#raise(command.origin_server_id);
    }
    Object.assign(server, { status: "revoked", seq: ++this.#seq });
    this.#log(audit);
    if (this.#config) {
      this.#config.active_servers--;
      if (this.#config.main_server_id === serverId) this.#config.main_server_id = "";
      this.#config.seq = this.#seq;
    }
    return undone;
  }

  async addSignIn(signIn: SignIn, now: number): Promise<void> {
    for (const [device, old] of this.#signIns) if (old.expires_at <= now) this.#signIns.delete(device);
    this.#signIns.set(signIn.device, copy(signIn));
  }
  async signIn(device: string, now: number): Promise<SignIn | null> {
    const found = this.#signIns.get(device);
    return found && found.expires_at > now ? copy(found) : null;
  }
  async claimSignIn(device: string, nonce: string, now: number): Promise<boolean> {
    const found = this.#signIns.get(device);
    if (!found || found.response_nonce !== "" || found.expires_at <= now) return false;
    for (const other of this.#signIns.values()) if (other.response_nonce === nonce) return false;
    found.response_nonce = nonce;
    return true;
  }
  async dropSignIn(device: string): Promise<void> {
    this.#signIns.delete(device);
  }
  async finishPairing(device: string, server: NewServer, audit: Omit<Audit, "seq">, now: number): Promise<boolean> {
    const signIn = this.#signIns.get(device);
    if (signIn?.purpose !== "pair" || signIn.response_nonce === "" || !this.#config) return false;
    this.#signIns.delete(device);
    this.#servers.set(server.server_id, {
      ...server,
      status: "active",
      gamemode: "",
      remote_enabled: true,
      abilities: [],
      version: "",
      format: 0,
      player_count: 0,
      max_players: 0,
      current_map: "",
      started_at: 0,
      tickrate: 0,
      avg_frame_ms: 0,
      poll_ms: 0,
      last_seen_at: 0,
      created_at: now,
      beat_at: 0,
      inbox: 0,
      viewed_until: 0,
      punishment_count: 0,
      seq: ++this.#seq,
      details: null,
    });
    this.#log(audit);
    this.#config.active_servers++;
    this.#config.main_server_id ||= server.server_id;
    this.#config.seq = this.#seq;
    return true;
  }
  async finishSession(device: string, session: Session, audit: Omit<Audit, "seq">): Promise<boolean> {
    const signIn = this.#signIns.get(device);
    if (signIn?.purpose !== "remote" || signIn.response_nonce === "") return false;
    this.#signIns.delete(device);
    if (!this.#active(session.origin_server_id) || !this.#active(session.target_server_id)?.remote_enabled) return false;
    for (const old of this.#sessions.values())
      if (old.ended === "" && old.steam_id === session.steam_id && old.origin_server_id === session.origin_server_id && old.target_server_id === session.target_server_id) old.ended = "A newer session replaced it.";
    this.#sessions.set(session.session_id, copy(session));
    this.#raise(session.origin_server_id);
    this.#log(audit);
    return true;
  }

  async look(view: View, enough: number, now: number): Promise<void> {
    for (const [id, old] of this.#views) if (old.until <= now) this.#views.delete(id);
    const old = this.#views.get(view.view_id);
    if (old && (old.origin_server_id !== view.origin_server_id || old.target_server_id !== view.target_server_id || old.steam_id !== view.steam_id)) return;
    if (old && old.sections === view.sections && old.until >= enough) return;
    const target = this.#servers.get(view.target_server_id);
    if (target) target.viewed_until = Math.max(target.viewed_until, view.until);
    if (!old || old.sections !== view.sections) this.#raise(view.target_server_id);
    this.#views.set(view.view_id, { ...(old ?? { sent: { target: 0, viewer: 0 }, mail: { target: [], viewer: [] } }), ...view });
  }
  async closeView(viewId: string, originId: string): Promise<void> {
    const view = this.#views.get(viewId);
    if (view?.origin_server_id !== originId) return;
    this.#views.delete(viewId);
    this.#raise(view.target_server_id);
  }
  async post(viewId: string, from: string, to: Side, body: string, now: number): Promise<boolean> {
    const view = this.#views.get(viewId);
    if (!view || view.until <= now || from !== (to === "target" ? view.origin_server_id : view.target_server_id)) return false;
    view.mail[to].push({ view_id: viewId, number: ++view.sent[to], body });
    this.#raise(to === "target" ? view.target_server_id : view.origin_server_id);
    return true;
  }
  async collect(viewId: string, side: Side, serverId: string, got: number): Promise<Mail[]> {
    const view = this.#views.get(viewId);
    if (!view || serverId !== (side === "target" ? view.target_server_id : view.origin_server_id)) return [];
    view.mail[side] = view.mail[side].filter((m) => m.number > got);
    return copy(view.mail[side]);
  }
  async session(sessionId: string): Promise<Session | null> {
    return copy(this.#sessions.get(sessionId) ?? null);
  }
  async sessions(now: number): Promise<Session[]> {
    return copy([...this.#sessions.values()].filter((s) => s.ended === "" && s.expires_at > now).reverse());
  }
  async endSessions(which: Record<string, string | undefined>, why: string, now: number): Promise<number> {
    let ended = 0;
    for (const session of this.#sessions.values()) {
      if (session.ended !== "" || Object.entries(which).some(([key, value]) => value !== undefined && session[key as keyof Session] !== value)) continue;
      session.ended = why;
      ended++;
      this.#raise(session.origin_server_id);
      for (const command of this.#commands.values())
        if (command.session_id === session.session_id && (command.status === "waiting" || command.status === "queued")) Object.assign(command, { status: "cancelled", result_message: why, completed_at: now });
    }
    return ended;
  }
  async queue(command: Command, idleMs: number, perMinute: number, now: number): Promise<"ok" | "again" | "limit" | "closed"> {
    if (this.#commands.has(command.id)) return "again";
    const target = this.#active(command.target_server_id);
    const own = command.session_id === "" && command.origin_server_id === command.target_server_id;
    if (!target || (!own && !target.remote_enabled)) return "closed";
    if (!own) {
      const session = this.#sessions.get(command.session_id);
      if (!session || session.ended !== "" || session.expires_at <= now || session.last_used_at + idleMs <= now) return "closed";
      if (session.origin_server_id !== command.origin_server_id || session.target_server_id !== command.target_server_id) return "closed";
      const running = session.window_at + 60_000 > now;
      if (running && session.window_count >= perMinute) return "limit";
      Object.assign(session, { last_used_at: now, window_at: running ? session.window_at : now, window_count: running ? session.window_count + 1 : 1 });
    }
    this.#commands.set(command.id, copy(command));
    this.#raise(command.origin_server_id, command.target_server_id);
    return "ok";
  }
  async command(id: string): Promise<Command | null> {
    return copy(this.#commands.get(id) ?? null);
  }
  async confirm(id: string, expiresAt: number, now: number): Promise<boolean> {
    const command = this.#commands.get(id);
    if (command?.status !== "waiting" || command.expires_at <= now) return false;
    Object.assign(command, { status: "queued", expires_at: expiresAt });
    this.#raise(command.origin_server_id, command.target_server_id);
    return true;
  }
  async advance(id: string, from: CommandStatus[], to: CommandStatus, message: string, expiresAt: number, boot: number, now: number): Promise<boolean> {
    const command = this.#commands.get(id);
    if (!command || !from.includes(command.status)) return false;
    const open = to === "waiting" || to === "queued" || to === "running";
    Object.assign(command, { status: to, result_message: message, expires_at: expiresAt || command.expires_at, boot, completed_at: open ? 0 : now });
    this.#raise(command.origin_server_id, to === "running" ? command.origin_server_id : command.target_server_id);
    return true;
  }
  async expireCommands(now: number, failure: string): Promise<number> {
    const due = [...this.#commands.values()].filter((c) => isOpen(c) && c.expires_at <= now);
    for (const command of due) {
      const message = command.status === "running" ? failure : command.status === "waiting" ? "It wasn't confirmed in time." : "The server didn't check in in time.";
      Object.assign(command, { status: command.status === "running" ? "failed" : "expired", result_message: message, completed_at: now });
      this.#raise(command.origin_server_id, command.target_server_id);
    }
    return due.length;
  }
  async cancelFor(serverId: string, message: string, now: number): Promise<number> {
    const open = [...this.#commands.values()].filter((c) => (c.status === "waiting" || c.status === "queued") && c.target_server_id === serverId && c.origin_server_id !== serverId);
    for (const command of open) {
      Object.assign(command, { status: "cancelled", result_message: message, completed_at: now });
      this.#raise(command.origin_server_id);
    }
    return open.length;
  }
  async inbox(serverId: string, now: number): Promise<Inbox> {
    const commands = [...this.#commands.values()];
    const watching = [...this.#views.values()].filter((v) => v.target_server_id === serverId && v.until > now);
    return copy({
      views: watching.map(({ sent: _sent, mail: _mail, ...view }) => view),
      mail: watching.flatMap((v) => v.mail.target),
      run: commands.filter((c) => c.target_server_id === serverId && (c.status === "queued" || c.status === "running") && c.expires_at > now),
      sent: commands.filter((c) => c.origin_server_id === serverId && (isOpen(c) || c.completed_at > now - 600_000)),
      sessions: [...this.#sessions.values()].filter((s) => s.origin_server_id === serverId && s.ended === "" && s.expires_at > now),
    });
  }
  async openCommands(): Promise<Command[]> {
    return copy([...this.#commands.values()].filter(isOpen).reverse());
  }
}

export const open = async () => new MemoryStore();
