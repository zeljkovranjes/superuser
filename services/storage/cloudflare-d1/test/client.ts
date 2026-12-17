// A test client for the worker: signs requests like Superuser does and reads the PNG answers.

import { env } from "cloudflare:workers";
import worker, { type Bindings } from "../src/index";
import { hmacHex } from "../src/sign";
import { encodeText } from "../src/text";

export const KEY = "superuser-test-access-key-000000000001";
export const ORIGIN = "https://storage.test";

export function randomHex(bytes = 16): string {
  return Array.from(crypto.getRandomValues(new Uint8Array(bytes)), (b) => b.toString(16).padStart(2, "0")).join("");
}

export interface SendOptions {
  key?: string;
  t?: number;
  address?: string;
  bindings?: Partial<Bindings>;
}

/** The full address of a signed request. */
export async function signedAddress(request: string, params: [string, string][], options: SendOptions = {}): Promise<string> {
  const query = [...params, ["n", randomHex()], ["t", String(options.t ?? Date.now())]].map(([k, v]) => `${k}=${v}`).join("&");
  const sig = await hmacHex(options.key ?? KEY, `${request}?${query}`);
  return `${options.address ?? ORIGIN}/v1/${request}?${query}&sig=${sig}`;
}

/** Runs the worker on `address`. */
export function fetchWorker(address: string, bindings: Partial<Bindings> = {}, init: { method?: string; headers?: Record<string, string> } = {}): Promise<Response> {
  const request = new Request<unknown, IncomingRequestCfProperties>(address, init);
  return worker.fetch(request, { ...env, ...bindings });
}

/** Sends a signed request and returns the JSON in the PNG answer. */
export async function send(request: string, params: [string, string][], options: SendOptions = {}): Promise<any> {
  const response = await fetchWorker(await signedAddress(request, params, options), options.bindings);
  if (response.status !== 200 || response.headers.get("content-type") !== "image/png") throw new Error(`not a picture: ${response.status}`);
  const text = await unpicture(new Uint8Array(await response.arrayBuffer()));
  if (text === null) throw new Error("the picture holds no answer");
  return JSON.parse(text);
}

async function inflate(bytes: Uint8Array<ArrayBuffer>): Promise<Uint8Array> {
  const stream = new Blob([bytes]).stream().pipeThrough(new DecompressionStream("deflate"));
  return new Uint8Array(await new Response(stream).arrayBuffer());
}

/** The pixel rows (RGBA) of a PNG made by the worker, after checking it is 8-bit RGBA, 256 wide, unfiltered. */
export async function pixels(png: Uint8Array): Promise<{ width: number; rows: number; rgba: Uint8Array }> {
  const view = new DataView(png.buffer, png.byteOffset, png.byteLength);
  let at = 8;
  let width = 0;
  let rows = 0;
  const idat: Uint8Array[] = [];
  while (at < png.length) {
    const length = view.getUint32(at);
    const type = String.fromCharCode(...png.subarray(at + 4, at + 8));
    if (type === "IHDR") {
      width = view.getUint32(at + 8);
      rows = view.getUint32(at + 12);
      if (png[at + 16] !== 8 || png[at + 17] !== 6) throw new Error("not 8-bit RGBA");
    } else if (type === "IDAT") idat.push(png.subarray(at + 8, at + 8 + length));
    at += 12 + length;
  }
  const joined = new Uint8Array(idat.reduce((n, p) => n + p.length, 0));
  let offset = 0;
  for (const part of idat) {
    joined.set(part, offset);
    offset += part.length;
  }
  const raw = await inflate(joined);
  const rgba = new Uint8Array(rows * width * 4);
  for (let row = 0; row < rows; row++) {
    if (raw[row * (width * 4 + 1)] !== 0) throw new Error("a row is filtered");
    rgba.set(raw.subarray(row * (width * 4 + 1) + 1, (row + 1) * (width * 4 + 1)), row * width * 4);
  }
  return { width, rows, rgba };
}

/** The bytes a picture carries: red, green and blue of each pixel in order. */
export async function pictureBytes(png: Uint8Array): Promise<Uint8Array> {
  const { width, rgba } = await pixels(png);
  if (width !== 256) throw new Error("not 256 wide");
  const out = new Uint8Array((rgba.length / 4) * 3);
  for (let p = 0, o = 0; p < rgba.length; p += 4) {
    if (rgba[p + 3] !== 255) throw new Error("alpha is not 255");
    out[o++] = rgba[p];
    out[o++] = rgba[p + 1];
    out[o++] = rgba[p + 2];
  }
  return out;
}

/** The JSON text a picture carries, or null when the length doesn't fit. */
export async function unpicture(png: Uint8Array): Promise<string | null> {
  const data = await pictureBytes(png);
  const length = new DataView(data.buffer).getUint32(0);
  if (length > data.length - 4) return null;
  if (data.subarray(4 + length).some((b) => b !== 0)) throw new Error("the padding is not zeros");
  return new TextDecoder().decode(data.subarray(4, 4 + length));
}

/** `batch` as base64url pieces of at most `size` characters. */
export function cut(batch: unknown, size = 6000): string[] {
  const text = encodeText(JSON.stringify(batch));
  const pieces: string[] = [];
  for (let at = 0; at < text.length; at += size) pieces.push(text.slice(at, at + size));
  return pieces;
}

/** Sends `pieces` as batch `u` of writer `w`: every piece but the last first (each must answer done:false), then the last. */
export async function pushPieces(w: string, u: number, pieces: string[]): Promise<any> {
  const piece = (i: number): [string, string][] => [
    ["w", w],
    ["u", String(u)],
    ["i", String(i)],
    ["c", String(pieces.length)],
    ["d", pieces[i]],
  ];
  for (let i = 0; i < pieces.length - 1; i++) {
    const answer = await send("records/push", piece(i));
    if (answer.ok !== true || answer.done !== false) return answer;
  }
  return send("records/push", piece(pieces.length - 1));
}
