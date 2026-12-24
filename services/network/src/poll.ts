// How often servers ask, and when their state is worth a write.

import type { Config, HostMode, Server, ServerLive } from "./adapter.ts";

const DAY_MS = 86_400_000;

export const DEFAULTS: Record<HostMode, { daily_budget: number; base_poll_ms: number }> = {
  cf_free: { daily_budget: 80_000, base_poll_ms: 15_000 },
  cf_paid: { daily_budget: 300_000, base_poll_ms: 5_000 },
  self_hosted: { daily_budget: 0, base_poll_ms: 3_000 },
};
/** The least and most each setting accepts. A free plan answers 100,000 requests a day, whatever is asked of it. */
export const LIMITS: Record<HostMode, { budget: [number, number]; base: [number, number] }> = {
  cf_free: { budget: [10_000, 95_000], base: [15_000, 300_000] },
  cf_paid: { budget: [100_000, 100_000_000], base: [2_000, 300_000] },
  self_hosted: { budget: [0, 0], base: [1_000, 300_000] },
};
/** On the free plan: from this share of the day's budget, at least this long. */
const STEPS: [number, number][] = [
  [0.9, 90_000],
  [0.8, 45_000],
];
const EMPTY_MS = 120_000;
const EMPTY_SELF_HOSTED_MS = 60_000;

/** The time until the next request, counted from the start of this one. */
export function nextPollMs(config: Pick<Config, "host_mode" | "daily_budget" | "base_poll_ms" | "active_servers">, used: number, awake: boolean): number {
  let wait = config.base_poll_ms;
  if (config.host_mode !== "self_hosted") {
    wait = Math.max(wait, Math.ceil((config.active_servers * DAY_MS) / config.daily_budget));
    if (config.host_mode === "cf_free") for (const [share, least] of STEPS) if (used >= config.daily_budget * share) wait = Math.max(wait, least);
  }
  if (awake) return wait;
  return Math.max(wait, config.host_mode === "self_hosted" ? EMPTY_SELF_HOSTED_MS : EMPTY_MS);
}

/** What one server's requests cost a day at this interval, for the estimate in the menu. */
export function requestsPerDay(servers: number, intervalMs: number): number {
  return Math.ceil((servers * DAY_MS) / intervalMs);
}

/** How long a held request waits between looks at the database. */
export function lookEveryMs(mode: HostMode): number {
  return mode === "self_hosted" ? 200 : 2_000;
}

/** The longest a stored last_seen_at gets behind while a server is online. */
export function staleMs(mode: HostMode): number {
  return mode === "self_hosted" ? 10_000 : 240_000;
}

/** Whether a server was heard of recently enough to count as online. */
export function isOnline(server: Pick<Server, "status" | "last_seen_at" | "poll_ms">, mode: HostMode, now: number): boolean {
  return server.status === "active" && server.last_seen_at > 0 && now - server.last_seen_at <= staleMs(mode) + server.poll_ms + 25_000;
}

/** Whether this state is worth writing. All servers together stay near 20,000 writes a day for changing player counts. */
export function worthWriting(server: Server, live: ServerLive, mode: HostMode, servers: number, now: number): boolean {
  const age = now - server.last_seen_at;
  if (age >= staleMs(mode)) return true;
  if (server.viewed_until > now) return true;
  if (live.started_at !== server.started_at || live.current_map !== server.current_map) return true;
  if ((live.player_count === 0) !== (server.player_count === 0)) return true;
  // It asks much less often from now on, and must not look offline until then
  if (live.poll_ms > server.poll_ms + 25_000) return true;
  if (live.max_players !== server.max_players && age >= 60_000) return true;
  if (live.player_count === server.player_count) return false;
  return age >= (mode === "self_hosted" ? 5_000 : Math.max(60_000, servers * 4_320));
}
