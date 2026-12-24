// Server tokens and everything else that is derived from the two secrets.

import { hmacHex, verify } from "../../storage/cloudflare-d1/src/sign.ts";

const encoder = new TextEncoder();

export interface Secrets {
  ownerSteamId: string;
  pairingSecret: string;
  tokenSecret: string;
}

// As the game writes them: a server without Steam (-nosteam) numbers its players differently, and one such player must not
// make a whole batch invalid. Only a sign-in proves an ID.
const STEAM_ID = /^[1-9]\d{0,19}$/;
export const HEX32 = /^[0-9a-f]{32}$/;
export const HEX64 = /^[0-9a-f]{64}$/;

export function isSteamId(text: unknown): text is string {
  return typeof text === "string" && STEAM_ID.test(text);
}

export function randomId(): string {
  return Array.from(crypto.getRandomValues(new Uint8Array(16)), (b) => b.toString(16).padStart(2, "0")).join("");
}

export async function sha256Hex(text: string): Promise<string> {
  const hash = new Uint8Array(await crypto.subtle.digest("SHA-256", encoder.encode(text)));
  return Array.from(hash, (b) => b.toString(16).padStart(2, "0")).join("");
}

export async function deriveToken(tokenSecret: string, serverId: string, salt: string): Promise<string> {
  return `${serverId}.${await hmacHex(tokenSecret, `superuser/network/server/v1\n${serverId}\n${salt}`)}`;
}

/**
 * The secret the servers' keys are made with. Without one of its own it comes from the pairing secret, behind a fixed text so
 * that the two never sign the same thing. Then changing the pairing secret unlinks every server.
 */
export function tokenSecretOr(given: string | undefined, pairingSecret: string): string {
  return given || (pairingSecret && `superuser/network/token-secret/v1\n${pairingSecret}`);
}

/** Why the backend's settings can't be used, or null. */
export function secretsProblem(secrets: Secrets): string | null {
  if (!/^\d{17}$/.test(secrets.ownerSteamId)) return "OWNER_STEAM_ID is missing or isn't a 17-digit Steam ID.";
  if (secrets.pairingSecret.length < 16 || secrets.pairingSecret.length > 128) return "PAIRING_SECRET is missing or isn't 16 to 128 characters.";
  if (secrets.tokenSecret.length < 32) return "TOKEN_SECRET is missing or shorter than 32 characters.";
  if (secrets.tokenSecret === secrets.pairingSecret) return "TOKEN_SECRET and PAIRING_SECRET must be different.";
  return null;
}

/** Whether two secrets are the same, in a time that doesn't depend on where they differ. */
export async function sameSecret(given: string, expected: string): Promise<boolean> {
  const probe = randomId();
  return verify(expected, probe, await hmacHex(given || "-", probe));
}

export { hmacHex, verify };
