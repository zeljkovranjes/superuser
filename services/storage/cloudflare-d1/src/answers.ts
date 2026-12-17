// The JSON answers of protocol version 1 and the sentences shown to the server owner.

export type Answer = { ok: boolean } & Record<string, unknown>;

export type Code = "setup" | "auth" | "clock" | "bad" | "writer" | "seq" | "pieces" | "size" | "busy";

export function refuse(code: Code, error: string, extra?: Record<string, unknown>): Answer {
  return { ok: false, code, error, ...extra };
}

export const NO_KEY = refuse(
  "setup",
  "The storage service has no usable access key. Set the ACCESS_KEY secret in the Worker's settings: 32 to 128 letters, digits and - . _ ~ + / =",
);
export const WRONG_KEY = refuse("auth", "The access key is wrong. Use the same key in Superuser and in the storage service.");
export const CLOCK = refuse("clock", "The game server's clock is more than five minutes off. Correct it and try again.");
export const FUTURE_CHANGE = refuse("clock", "The change number is too far in the future. Check the game server's clock.");
export const NOT_SIGNED = refuse("bad", "The request is not signed.");
export const MISSING_PIECES = refuse("pieces", "Part of the upload is missing. Send the whole batch again.");
export const BUSY = refuse("busy", "The database did not answer. Try again later.");

export function bad(what: string): Answer {
  return refuse("bad", `The request is malformed: ${what}.`);
}

export function otherWriter(writer: string): Answer {
  return refuse("writer", "Another server writes to this database. Restore from it or replace it to use it here.", {
    writer,
  });
}

export function oldChange(seq: number): Answer {
  return refuse("seq", "This change is not newer than the last change the database applied.", { seq });
}
