// What the network API needs from a database. The API speaks only to this interface: no query language, no driver, no
// transaction object ever crosses it. services/network/README.md, "Adding a database", explains how to write one, and
// test/suite.ts runs against any implementation.
//
// Rules every adapter keeps:
// - Atomic: each method marked ATOMIC happens entirely or not at all, also when requests race each other.
// - Order: every change gets a number, `seq`. Numbers only grow, and they become visible in order: once any reader has
//   seen a store whose `seq` is S, no change numbered S or lower may appear later. A database that can commit two
//   transactions out of order must take the numbers under a lock held until the commit (for example by updating one
//   counter row first), because a reader asks for "everything after S" and would otherwise skip a change for good.
// - Times are milliseconds since 1970 (UTC), given by the caller. An adapter never reads a clock.
// - Text is stored exactly as given.

export type ServerStatus = "active" | "revoked";
export type PunishmentType = "ban" | "gag" | "warn";
export type HostMode = "cf_free" | "cf_paid" | "self_hosted";
export type StaffScope = "global" | "scoped";

export interface Config {
  host_mode: HostMode;
  daily_budget: number;
  base_poll_ms: number;
  owner_steam_id: string;
  /** The server that gives and removes network ranks; "" while there is none. */
  main_server_id: string;
  /** Which network permissions each rank holds, kept by the main server. */
  rank_permissions: Record<string, string[]>;
  /** Ask for the confirmation page on every remote action, not only the risky ones. */
  confirm_all: boolean;
  /** Servers with status "active", kept with every change of a status. */
  active_servers: number;
  /** The seq of the last change to this configuration. */
  seq: number;
}

/** What one action needs on a server: possible there, or why not in one plain sentence. */
export interface Ability {
  action: string;
  why: string;
}

/** Details that change rarely. A change of any of them is a change of the network (it gets a seq). */
export interface ServerProfile {
  name: string;
  address: string;
  gamemode: string;
  remote_enabled: boolean;
  abilities: Ability[];
  /** Its Superuser version, and the format of the panel messages it speaks. */
  version: string;
  format: number;
}

/** Details that change all the time. They never get a seq. */
export interface ServerLive {
  player_count: number;
  max_players: number;
  current_map: string;
  /** When the server process started. */
  started_at: number;
  tickrate: number;
  avg_frame_ms: number;
  poll_ms: number;
}

/** For the quick look at a server. Sent and stored only while someone looks. */
export interface ServerDetails {
  /** [id, title, version, enabled 0|1] */
  modules: [string, string, string, number][];
  /** [steam id, name, ping, rank] */
  players: [string, string, number, string][];
  /** Maps the server offers: [ident, title] */
  maps: [string, string][];
}

export interface Server extends ServerProfile, ServerLive {
  server_id: string;
  token_hash: string;
  /** Random per server. The token is derived from it and a secret the database never holds. */
  token_salt: string;
  status: ServerStatus;
  last_seen_at: number;
  created_at: number;
  /** The time in the newest request whose state was stored: an older or repeated request never undoes a newer one. */
  beat_at: number;
  /** Goes up whenever something waits for this server alone: commands, results, sessions, viewers. */
  inbox: number;
  /** Someone looks at this server until then. */
  viewed_until: number;
  /** Punishments this server ever made. */
  punishment_count: number;
  seq: number;
}

export type ListedServer = Server & { details: ServerDetails | null };

export interface NewServer {
  server_id: string;
  token_hash: string;
  token_salt: string;
  name: string;
  address: string;
}

export interface Punishment {
  seq: number;
  id: string;
  type: PunishmentType;
  target_steam_id: string;
  target_name: string;
  reason: string;
  /** 0: never. */
  expires_at: number;
  actor_steam_id: string;
  actor_name: string;
  origin_server_id: string;
  /** null: the whole network. */
  target_server_id: string | null;
  points: number;
  revoked: boolean;
  revoked_by: string;
  revoke_reason: string;
  /** When staff made it, by the origin server's clock. */
  created_at: number;
  /** When it reached the backend, by the backend's clock: what a rollback goes by, so a server can't date its way out. */
  received_at: number;
  updated_at: number;
}

export interface Staff {
  seq: number;
  steam_id: string;
  name: string;
  /** "" once removed: the row stays so that every server hears of the removal. */
  rank_id: string;
  scope: StaffScope;
  /** The servers of a scoped rank. */
  servers: string[];
  origin_server_id: string;
  updated_by: string;
  updated_at: number;
}

export interface Audit {
  seq: number;
  /** The id of the change it records. A change whose id is here was applied and is never applied again. */
  id: string;
  action: string;
  actor_steam_id: string;
  actor_name: string;
  origin_server_id: string;
  target_steam_id: string;
  summary: string;
  created_at: number;
}

/** The changes of one signed batch, already checked by the API. */
export interface Plan {
  punishments: Omit<Punishment, "seq">[];
  staff: Omit<Staff, "seq">[];
  rank_permissions: Record<string, string[]> | null;
  profile: ServerProfile | null;
  audit: Omit<Audit, "seq">[];
}

export interface Changes {
  /** Where the reader continues. */
  cursor: number;
  more: boolean;
  punishments: Punishment[];
  staff: Staff[];
  servers: Server[];
  audit: Audit[];
}

export type CommandAction =
  | "change_map"
  | "restart_server"
  | "toggle_module"
  | "change_settings"
  | "change_rank"
  | "kick_player"
  | "broadcast_message"
  | "run_command"
  | OwnerAction;
/** What only the network owner does, for the whole network. The backend does it itself once the page is confirmed. */
export type OwnerAction = "change_staff" | "change_config" | "revoke_server" | "revoke_punishment" | "end_session";
/** waiting: for its confirmation page. cancelled: taken back before it ran. */
export type CommandStatus = "waiting" | "queued" | "running" | "succeeded" | "failed" | "expired" | "cancelled";

export interface Command {
  id: string;
  target_server_id: string;
  origin_server_id: string;
  /** "" when the target is the origin itself: a local action that server wants confirmed on the page. */
  session_id: string;
  actor_steam_id: string;
  actor_name: string;
  action: CommandAction;
  payload_json: string;
  status: CommandStatus;
  result_message: string;
  created_at: number;
  /** Waiting: dropped then. Queued: never starts after it. Running: counted as failed then. */
  expires_at: number;
  completed_at: number;
  /** restart_server: the target's start time when it accepted. A check-in with another one means it came back. */
  boot: number;
}

export interface Session {
  session_id: string;
  steam_id: string;
  actor_name: string;
  origin_server_id: string;
  target_server_id: string;
  created_at: number;
  expires_at: number;
  last_used_at: number;
  /** The minute being counted, and the commands in it. */
  window_at: number;
  window_count: number;
  /** "" while it is open, else why it ended. */
  ended: string;
}

/** A Steam sign-in on its way. purpose: link a server, open a remote session, or log the browser in for a confirmation page. */
export interface SignIn {
  device: string;
  purpose: "pair" | "remote" | "login";
  steam_id: string;
  /** JSON of what the sign-in is for. */
  detail: string;
  response_nonce: string;
  expires_at: number;
}

/** One staff member's window showing another server: a mailbox in each direction between the two game servers. */
export interface View {
  view_id: string;
  origin_server_id: string;
  target_server_id: string;
  steam_id: string;
  /** The sections that are open, comma separated: the target sends only what they need. */
  sections: string;
  /** Closed then unless someone still looks. */
  until: number;
}
export type Side = "target" | "viewer";
export interface Mail {
  view_id: string;
  number: number;
  body: string;
}

export interface Inbox {
  /** For this server to run. */
  run: Command[];
  /** Commands this server sent whose result is less than ten minutes old, or still open. */
  sent: Command[];
  /** Open sessions started on this server. */
  sessions: Session[];
  /** Who looks at this server now, and their messages not collected yet, in order. */
  views: View[];
  mail: Mail[];
}

export interface Glance {
  server: Server | null;
  seq: number;
  /** Requests counted for the day asked about. */
  used: number;
}

export interface Pulse {
  seq: number;
  inbox: number;
  active: boolean;
  /** last_seen_at of the watched server, or 0. */
  watched: number;
}

export interface Store {
  /** Shown to the network owner, e.g. "Cloudflare D1". */
  readonly name: string;

  // ---- Reading

  /** The server, the store's seq and the requests counted on `day` ("2026-12-23"), in one cheap read: every request starts with it. */
  glance(serverId: string, day: string): Promise<Glance>;
  /** Just enough to know whether a held request has something to answer. Called often: keep it to a few rows. */
  pulse(serverId: string, watched: string): Promise<Pulse>;
  /**
   * ATOMIC. The key that signs, kept for good: `fresh` when there is none yet, else the stored one. Two that ask at the same
   * time get the same answer. Never part of `config` or of any other answer.
   */
  signingKey(fresh: string): Promise<string>;
  /** The configuration, creating it with `defaults` when there is none. */
  config(defaults: Config): Promise<Config>;
  servers(): Promise<ListedServer[]>;
  server(serverId: string): Promise<ListedServer | null>;
  /** The punishments with these ids. */
  punishments(ids: string[]): Promise<Punishment[]>;
  staffMember(steamId: string): Promise<Staff | null>;
  /** The staff rows of these players. */
  staff(steamIds: string[]): Promise<Staff[]>;
  /** How many punishments `revokeServer` would undo. */
  undoable(serverId: string, since: number): Promise<number>;
  /** Which of these change ids were applied already. */
  applied(ids: string[]): Promise<string[]>;
  /** A player's punishments on every server, newest first, at most `most`. */
  history(steamId: string, most: number): Promise<Punishment[]>;

  /**
   * Changes numbered after `after`, in order, at most about `most` rows. `cursor` is the last number the answer covers:
   * with `more` false, the store's seq as it was when (or before) the rows were read.
   */
  changes(after: number, most: number): Promise<Changes>;

  /**
   * The start of a full load: the store's seq, and the numbers that cut everything in force at `now` into pages of
   * `size` punishments (each the last number of its page, without the final page).
   */
  loadPlan(now: number, size: number): Promise<{ seq: number; marks: number[] }>;
  /**
   * The punishments in force numbered after `after` up to `until`. One changed since the plan has a newer number and is
   * left out here: the reader gets it from `changes( seq )`.
   */
  loadPage(after: number, until: number, now: number): Promise<Punishment[]>;
  /** Staff who hold a rank. */
  loadStaff(): Promise<Staff[]>;
  /** The newest audit entries, oldest first. */
  loadAudit(most: number): Promise<Audit[]>;

  // ---- Changing

  /**
   * ATOMIC. Writes a checked batch of `serverId` and numbers every row in it. False, with nothing written, when the
   * server isn't active any more: a batch may never slip in after its server was revoked and rolled back.
   * A punishment that exists is replaced, but a revoked one stays revoked. An audit id that exists is left as it is.
   * Each new punishment adds one to the server's punishment_count.
   */
  apply(serverId: string, plan: Plan, now: number): Promise<boolean>;

  /** Keeps piece `index` of an upload, dropping pieces of the server's older uploads. */
  savePiece(serverId: string, upload: number, index: number, text: string): Promise<void>;
  /** Pieces 0 to `count - 1` in order, or null when one is missing. */
  readPieces(serverId: string, upload: number, count: number): Promise<string[] | null>;
  dropPieces(serverId: string, upload: number): Promise<void>;

  /**
   * ATOMIC. Stores a server's live state and last_seen_at. Nothing when `beatAt` isn't newer than the stored one.
   * `details` null clears them, undefined leaves them. Never takes a seq.
   */
  touch(serverId: string, live: ServerLive, details: ServerDetails | null | undefined, beatAt: number, now: number): Promise<void>;
  /** Adds to the day's request count. */
  count(day: string, requests: number): Promise<void>;

  /** ATOMIC. Writes the given settings with an audit entry, whose number becomes the configuration's seq. False when the audit id was used before. */
  configure(change: Partial<Omit<Config, "seq" | "active_servers">>, audit: Omit<Audit, "seq">): Promise<boolean>;

  /**
   * ATOMIC. Revokes the server (its token stops working with the same commit), revokes its punishments received at or
   * after `since` (null: none) in the name of the audit's actor, ends the sessions and open commands from and to it,
   * clears main_server_id if it was the main server, and lowers active_servers. Every changed row gets a number. False
   * when it isn't active or the audit id was used before; else how many punishments were undone.
   */
  revokeServer(serverId: string, since: number | null, audit: Omit<Audit, "seq">, now: number): Promise<number | false>;

  // ---- Signing in with Steam

  /** Also forgets sign-ins that ran out. */
  addSignIn(signIn: SignIn, now: number): Promise<void>;
  signIn(device: string, now: number): Promise<SignIn | null>;
  /** ATOMIC. Takes the sign-in for one answer from Steam. False when it was taken, ran out, or `nonce` was used before. */
  claimSignIn(device: string, nonce: string, now: number): Promise<boolean>;
  dropSignIn(device: string): Promise<void>;
  /**
   * ATOMIC. Ends a claimed "pair" sign-in: adds the server as active, makes it the main server when there is none and
   * raises active_servers. False when the sign-in isn't there any more.
   */
  finishPairing(device: string, server: NewServer, audit: Omit<Audit, "seq">, now: number): Promise<boolean>;
  /** ATOMIC. Ends a claimed "remote" sign-in: opens the session and ends an older one of the same person, server and target. */
  finishSession(device: string, session: Session, audit: Omit<Audit, "seq">, now: number): Promise<boolean>;

  // ---- Remote management

  /**
   * ATOMIC. Opens a view or keeps it open until `view.until`, and sets the target's viewed_until. Raises the target's inbox
   * when the view is new or its sections changed. Writes nothing when it is the same and open until `enough` or later.
   * Forgets views that ran out, with their mail.
   */
  look(view: View, enough: number, now: number): Promise<void>;
  /** Forgets a view of `originId` with its mail. */
  closeView(viewId: string, originId: string): Promise<void>;
  /**
   * ATOMIC. Adds a message for `to`, numbered from 1 within the view and side, and raises that server's inbox. False when
   * the view ran out or `from` isn't the server on the other side.
   */
  post(viewId: string, from: string, to: Side, body: string, now: number): Promise<boolean>;
  /** Forgets messages up to `got` and answers the later ones in order. Only for the server on that side. */
  collect(viewId: string, side: Side, serverId: string, got: number): Promise<Mail[]>;
  session(sessionId: string): Promise<Session | null>;
  sessions(now: number): Promise<Session[]>;
  /** ATOMIC. Ends the open sessions that match every given field, cancels their waiting and queued commands. How many ended. */
  endSessions(which: { session_id?: string; steam_id?: string; origin_server_id?: string; target_server_id?: string }, why: string, now: number): Promise<number>;
  /**
   * ATOMIC. Queues a command: only while its session is open and unused for less than `idleMs`, with fewer than
   * `perMinute` commands in the running minute, and its target active with remote management on. Raises both inboxes.
   * A command whose target is its origin has no session and needs only the server to be active.
   * "again" when the id exists already (nothing changes), "limit" over the limit, "closed" for the rest.
   */
  queue(command: Command, idleMs: number, perMinute: number, now: number): Promise<"ok" | "again" | "limit" | "closed">;
  command(id: string): Promise<Command | null>;
  /** ATOMIC. waiting -> queued with a new end. False when it isn't waiting any more. */
  confirm(id: string, expiresAt: number, now: number): Promise<boolean>;
  /** ATOMIC. Moves a command on from one of `from`. False when it is in none of them. Raises the origin's inbox, and the target's unless `to` is running (the target is who said so). */
  advance(id: string, from: CommandStatus[], to: CommandStatus, message: string, expiresAt: number, boot: number, now: number): Promise<boolean>;
  /** ATOMIC. waiting or queued past its end -> expired, running past its end -> failed. Raises the inboxes. How many moved. */
  expireCommands(now: number, failure: string): Promise<number>;
  /** ATOMIC. Cancels every waiting or queued command other servers sent to this target. */
  cancelFor(serverId: string, message: string, now: number): Promise<number>;
  inbox(serverId: string, now: number): Promise<Inbox>;
  /** Every waiting, queued or running command, newest first. */
  openCommands(): Promise<Command[]>;
}
