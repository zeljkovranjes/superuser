// The access key: the ACCESS_KEY secret, set in the Worker's settings. Nothing else is ever a key.

export const MIN_KEY_LENGTH = 32;
export const MAX_KEY_LENGTH = 128;
// The same rule Superuser applies when the owner enters the key: 32 to 128 letters, digits and - . _ ~ + / =
// (what hex, base64 and password generators without symbols give). A key outside it could be set here but never
// entered in game.
const KEY = /^[A-Za-z0-9._~+/=-]{32,128}$/;

/** The access key, or null when ACCESS_KEY is missing or is not 32 to 128 of the allowed characters. */
export function findKey(env: { ACCESS_KEY?: string }): string | null {
  const key = env.ACCESS_KEY ?? "";
  return KEY.test(key) ? key : null;
}
