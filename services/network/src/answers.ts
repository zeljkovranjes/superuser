export type Code =
  | "setup"
  | "auth"
  | "revoked"
  | "clock"
  | "bad"
  | "denied"
  | "missing"
  | "conflict"
  | "pieces"
  | "limit"
  | "busy";

export const HTTP_STATUS: Record<Code, number> = {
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
  busy: 503,
};

/** A refusal with a sentence for people. Thrown by the API, answered by the routes. */
export class Refusal extends Error {
  readonly code: Code;
  constructor(code: Code, message: string) {
    super(message);
    this.code = code;
  }
}

export function bad(what: string): Refusal {
  return new Refusal("bad", `The request is malformed: ${what}.`);
}

export const NOT_LINKED = "This server isn't linked, or its key is wrong. Link it again.";
export const REMOVED = "The network owner removed this server from the network.";
export const WRONG_SECRET = "The pairing secret is wrong.";
export const STEAM_DOWN = "Steam didn't answer, so the sign-in couldn't be confirmed. Try again in a few minutes.";
export const SIGN_IN_EXPIRED = "This sign-in ran out or was already used. Start again in Superuser.";
