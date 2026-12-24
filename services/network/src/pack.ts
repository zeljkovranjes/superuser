// Rows as lists of values for the game route. Reading a picture costs the game per byte, and names of fields repeated
// for every row would double it. The order here is the protocol: SuperuserNetworkWire.csx reads the same.

import type { Audit, Command, ListedServer, Punishment, Server, Session, Staff } from "./adapter.ts";

export const packPunishment = (p: Punishment) => [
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
  p.updated_at,
];

export const packStaff = (s: Staff) => [s.seq, s.steam_id, s.name, s.rank_id, s.scope, s.servers, s.origin_server_id, s.updated_by, s.updated_at];

export const packAudit = (a: Audit) => [a.seq, a.id, a.action, a.actor_steam_id, a.actor_name, a.origin_server_id, a.target_steam_id, a.summary, a.created_at];

// The changes of an upload, the other way round: the first value says which kind. Game servers send as many as fit.
const CHANGES: Record<string, [string, string[]]> = {
  p: ["punish", ["id", "type", "steam", "name", "reason", "expires", "created", "actor", "actor_name", "rank", "points", "everywhere"]],
  r: ["revoke", ["id", "punishment", "reason", "actor", "actor_name"]],
  a: ["amend", ["id", "punishment", "reason", "expires", "actor", "actor_name"]],
  s: ["staff", ["id", "steam", "name", "rank", "scope", "servers", "actor", "actor_name"]],
  k: ["ranks", ["id", "permissions", "actor", "actor_name"]],
};

/** A change as an object. Anything else is answered as it is, for the API to refuse. */
export function unpackChange(change: unknown): unknown {
  if (!Array.isArray(change)) return change;
  const shape = Object.hasOwn(CHANGES, change[0] as string) ? CHANGES[change[0] as string] : undefined;
  if (!shape || change.length !== shape[1].length + 1) return change;
  const read: Record<string, unknown> = { op: shape[0] };
  shape[1].forEach((name, i) => (read[name] = change[i + 1]));
  if ("everywhere" in read) read.everywhere = read.everywhere === 1;
  return read;
}

/** What every server may know of another. */
export const publicServer = (s: Server) => ({
  seq: s.seq,
  server_id: s.server_id,
  name: s.name,
  address: s.address,
  status: s.status,
  gamemode: s.remote_enabled ? s.gamemode : "",
  remote_enabled: s.remote_enabled,
  abilities: s.remote_enabled ? s.abilities.map((a) => [a.action, a.why]) : [],
  version: s.version,
  format: s.format,
});

/** One row of the server list. Map and details only with remote management on. */
export const liveServer = (s: ListedServer, online: boolean, details: boolean) => ({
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
  uptime_sec: s.remote_enabled && s.started_at > 0 && online ? Math.max(0, Math.round((s.last_seen_at - s.started_at) / 1000)) : 0,
  details: details && s.remote_enabled ? s.details : null,
});

export const publicCommand = (c: Command) => ({
  id: c.id,
  target: c.target_server_id,
  origin: c.origin_server_id,
  actor: c.actor_steam_id,
  actor_name: c.actor_name,
  action: c.action,
  payload: JSON.parse(c.payload_json) as unknown,
  status: c.status,
  message: c.result_message,
  created_at: c.created_at,
  expires_at: c.expires_at,
  completed_at: c.completed_at,
});

export const publicSession = (s: Session) => ({
  id: s.session_id,
  steam_id: s.steam_id,
  name: s.actor_name,
  origin: s.origin_server_id,
  target: s.target_server_id,
  created_at: s.created_at,
  expires_at: s.expires_at,
  last_used_at: s.last_used_at,
});
