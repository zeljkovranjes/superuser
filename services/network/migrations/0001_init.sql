-- Superuser network, protocol version 1. The same tables on Cloudflare D1 and in SQLite.
-- Times are milliseconds since 1970 (UTC). Every seq comes from the one counter network_config.seq, taken in the same
-- transaction as the rows it numbers, so one cursor covers all tables and numbers become visible in order.

CREATE TABLE servers (
  server_id TEXT PRIMARY KEY NOT NULL,
  name TEXT NOT NULL,
  address TEXT NOT NULL,
  token_hash TEXT NOT NULL,
  token_salt TEXT NOT NULL,
  status TEXT NOT NULL CHECK (status IN ('active', 'revoked')),
  player_count INTEGER NOT NULL DEFAULT 0,
  last_seen_at INTEGER NOT NULL DEFAULT 0,
  created_at INTEGER NOT NULL,
  seq INTEGER NOT NULL,
  gamemode TEXT NOT NULL DEFAULT '',
  current_map TEXT NOT NULL DEFAULT '',
  max_players INTEGER NOT NULL DEFAULT 0,
  -- The uptime is the time since then
  started_at INTEGER NOT NULL DEFAULT 0,
  tickrate REAL NOT NULL DEFAULT 0,
  avg_frame_ms REAL NOT NULL DEFAULT 0,
  poll_ms INTEGER NOT NULL DEFAULT 0,
  beat_at INTEGER NOT NULL DEFAULT 0,
  inbox INTEGER NOT NULL DEFAULT 0,
  viewed_until INTEGER NOT NULL DEFAULT 0,
  punishment_count INTEGER NOT NULL DEFAULT 0,
  remote_enabled INTEGER NOT NULL DEFAULT 1,
  abilities TEXT NOT NULL DEFAULT '[]',
  version TEXT NOT NULL DEFAULT '',
  format INTEGER NOT NULL DEFAULT 0,
  -- Last, because they are large and most reads leave them out. NULL while nobody looks at the server
  enabled_modules TEXT,
  online_players TEXT,
  maps TEXT
) WITHOUT ROWID;

CREATE TABLE punishments (
  seq INTEGER PRIMARY KEY AUTOINCREMENT,
  id TEXT NOT NULL UNIQUE,
  type TEXT NOT NULL CHECK (type IN ('ban', 'gag', 'warn')),
  target_steam_id TEXT NOT NULL,
  target_name TEXT NOT NULL,
  reason TEXT NOT NULL,
  -- 0: never
  expires_at INTEGER NOT NULL,
  actor_steam_id TEXT NOT NULL,
  actor_name TEXT NOT NULL,
  origin_server_id TEXT NOT NULL,
  -- NULL: the whole network
  target_server_id TEXT,
  points INTEGER NOT NULL DEFAULT 0,
  revoked INTEGER NOT NULL DEFAULT 0,
  revoked_by TEXT NOT NULL DEFAULT '',
  revoke_reason TEXT NOT NULL DEFAULT '',
  created_at INTEGER NOT NULL,
  received_at INTEGER NOT NULL,
  updated_at INTEGER NOT NULL
);
CREATE INDEX punishments_by_target ON punishments (target_steam_id);

CREATE TABLE staff_ranks (
  seq INTEGER PRIMARY KEY AUTOINCREMENT,
  steam_id TEXT NOT NULL UNIQUE,
  name TEXT NOT NULL,
  -- '' once removed: the row tells the servers
  rank_id TEXT NOT NULL,
  scope TEXT NOT NULL CHECK (scope IN ('global', 'scoped')),
  origin_server_id TEXT NOT NULL,
  updated_by TEXT NOT NULL,
  updated_at INTEGER NOT NULL
);

CREATE TABLE staff_rank_servers (
  steam_id TEXT NOT NULL,
  server_id TEXT NOT NULL,
  PRIMARY KEY (steam_id, server_id)
) WITHOUT ROWID;

CREATE TABLE audit_log (
  seq INTEGER PRIMARY KEY AUTOINCREMENT,
  id TEXT NOT NULL UNIQUE,
  action TEXT NOT NULL,
  actor_steam_id TEXT NOT NULL,
  actor_name TEXT NOT NULL,
  origin_server_id TEXT NOT NULL,
  target_steam_id TEXT NOT NULL,
  summary TEXT NOT NULL,
  created_at INTEGER NOT NULL
);

CREATE TABLE network_config (
  key TEXT PRIMARY KEY NOT NULL,
  value NOT NULL
) WITHOUT ROWID;
INSERT INTO network_config (key, value) VALUES ('seq', 0), ('config_seq', 0);

CREATE TABLE daily_usage (
  utc_date TEXT PRIMARY KEY NOT NULL,
  request_count INTEGER NOT NULL
) WITHOUT ROWID;

-- Pieces of an upload on its way
CREATE TABLE pieces (
  server_id TEXT NOT NULL,
  upload INTEGER NOT NULL,
  piece INTEGER NOT NULL,
  body TEXT NOT NULL,
  PRIMARY KEY (server_id, upload, piece)
) WITHOUT ROWID;

CREATE TABLE sign_ins (
  device TEXT PRIMARY KEY NOT NULL,
  purpose TEXT NOT NULL,
  steam_id TEXT NOT NULL,
  detail TEXT NOT NULL,
  response_nonce TEXT NOT NULL DEFAULT '',
  expires_at INTEGER NOT NULL
) WITHOUT ROWID;

CREATE TABLE remote_sessions (
  session_id TEXT PRIMARY KEY NOT NULL,
  steam_id TEXT NOT NULL,
  actor_name TEXT NOT NULL,
  origin_server_id TEXT NOT NULL,
  target_server_id TEXT NOT NULL,
  created_at INTEGER NOT NULL,
  expires_at INTEGER NOT NULL,
  last_used_at INTEGER NOT NULL,
  window_at INTEGER NOT NULL,
  window_count INTEGER NOT NULL,
  ended TEXT NOT NULL DEFAULT ''
) WITHOUT ROWID;

CREATE TABLE remote_commands (
  id TEXT PRIMARY KEY NOT NULL,
  target_server_id TEXT NOT NULL,
  origin_server_id TEXT NOT NULL,
  session_id TEXT NOT NULL,
  actor_steam_id TEXT NOT NULL,
  actor_name TEXT NOT NULL,
  action TEXT NOT NULL,
  payload_json TEXT NOT NULL,
  status TEXT NOT NULL CHECK (status IN ('waiting', 'queued', 'running', 'succeeded', 'failed', 'expired', 'cancelled')),
  result_message TEXT NOT NULL DEFAULT '',
  created_at INTEGER NOT NULL,
  expires_at INTEGER NOT NULL,
  -- 0 while it is open
  completed_at INTEGER NOT NULL DEFAULT 0,
  boot INTEGER NOT NULL DEFAULT 0
) WITHOUT ROWID;
CREATE INDEX remote_commands_by_completion ON remote_commands (completed_at);

-- A staff member's window on another server, and its messages in both directions until they are collected.
CREATE TABLE views (
  view_id TEXT PRIMARY KEY NOT NULL,
  origin_server_id TEXT NOT NULL,
  target_server_id TEXT NOT NULL,
  steam_id TEXT NOT NULL,
  sections TEXT NOT NULL,
  until INTEGER NOT NULL,
  -- The last number given out in each direction
  to_target INTEGER NOT NULL DEFAULT 0,
  to_viewer INTEGER NOT NULL DEFAULT 0
) WITHOUT ROWID;

CREATE TABLE view_mail (
  view_id TEXT NOT NULL,
  side TEXT NOT NULL CHECK (side IN ('target', 'viewer')),
  number INTEGER NOT NULL,
  body TEXT NOT NULL,
  PRIMARY KEY (view_id, side, number)
) WITHOUT ROWID;
