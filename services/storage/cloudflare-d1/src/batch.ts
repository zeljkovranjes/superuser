// A batch of changes: base64url of {"put":[["path","body"], ...],"del":["path", ...],"complete":true}.

import { type Answer, bad, refuse } from "./answers";
import { decodeText, isCleanText, isPath, utf8Bytes } from "./text";

export const MOST_BODY_BYTES = 1_000_000;
// A record must always fit in one answer (2,097,152 bytes of JSON) when it is read back, however much its text grows
// when written as JSON: one that would not is refused when it is sent, not when a restore needs it.
export const MOST_ENTRY_BYTES = 2_000_000;

export interface Put {
  path: string;
  body: string;
  /** UTF-8 bytes of the body. */
  size: number;
  /** `JSON.stringify([path, body])`: the record as it travels in a records/pull answer. */
  entry: string;
  /** UTF-8 bytes of `entry`. */
  wire: number;
}

export interface Batch {
  put: Put[];
  del: string[];
  complete: boolean;
}

function parse(text: string): Record<string, unknown> | null {
  const json = decodeText(text);
  if (json === null) return null;
  try {
    const value: unknown = JSON.parse(json);
    return typeof value === "object" && value !== null && !Array.isArray(value) ? (value as Record<string, unknown>) : null;
  } catch {
    return null;
  }
}

/** The batch in the joined pieces `text`, or the refusal to answer. Each path may appear once in a batch. */
export function readBatch(text: string): Batch | Answer {
  const json = parse(text);
  if (json === null) return bad("the batch is not base64url of a JSON object");
  for (const name of Object.keys(json)) if (name !== "put" && name !== "del" && name !== "complete") return bad(`the batch has an unknown field "${name}"`);
  const put = json.put ?? [];
  const del = json.del ?? [];
  const complete = json.complete ?? false;
  if (!Array.isArray(put) || !Array.isArray(del) || typeof complete !== "boolean") return bad("put, del or complete has the wrong type");

  const seen = new Set<string>();
  const batch: Batch = { put: [], del: [], complete };
  for (const item of put) {
    if (!Array.isArray(item) || item.length !== 2 || !isPath(item[0]) || typeof item[1] !== "string" || !isCleanText(item[1]))
      return bad("a put is not a path and a body (without U+0000)");
    if (seen.has(item[0])) return bad("a path appears twice in the batch");
    seen.add(item[0]);
    const size = utf8Bytes(item[1]);
    if (size > MOST_BODY_BYTES) return refuse("size", `The record ${item[0]} is larger than 1,000,000 bytes.`);
    const entry = JSON.stringify(item);
    const wire = utf8Bytes(entry);
    if (wire > MOST_ENTRY_BYTES) return refuse("size", `The record ${item[0]} is too large to read back in one answer.`);
    batch.put.push({ path: item[0], body: item[1], size, entry, wire });
  }
  for (const path of del) {
    if (!isPath(path)) return bad("a delete is not a path");
    if (seen.has(path)) return bad("a path appears twice in the batch");
    seen.add(path);
    batch.del.push(path);
  }
  return batch;
}
