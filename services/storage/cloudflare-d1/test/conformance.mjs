#!/usr/bin/env node
// Runs Superuser's remote storage protocol (version 1) against any service and prints one line per check.
//
//   node test/conformance.mjs <address> [access key]
//
// Without the second argument the key is read from the environment variable SUPERUSER_STORAGE_KEY, so it need not
// appear on a command line.
//
// WARNING: this wipes the database behind the service. Every record is deleted, and the database ends empty,
// complete, and claimed by this script. Never point it at a database you want to keep.
// Needs Node 20 or later and nothing else.

import { createHmac, randomBytes } from "node:crypto";
import { inflateSync } from "node:zlib";

const address = process.argv[2];
const key = process.argv[3] ?? process.env.SUPERUSER_STORAGE_KEY;
if (!address || !key) {
  console.error("Usage: node test/conformance.mjs <address> [access key]");
  console.error("Without the access key argument, the key is read from SUPERUSER_STORAGE_KEY.");
  console.error("This deletes every record in the database behind that address.");
  process.exit(2);
}
const base = address.replace(/\/+$/, "");
const ME = randomBytes(16).toString("hex");
const OTHER = randomBytes(16).toString("hex");
let u = 0;
let failures = 0;

// ---- Requests and answers ----

const b64url = (text) => Buffer.from(text, "utf8").toString("base64url");

async function sendRaw(request, params, { secret = key, t = Date.now() } = {}) {
  const query = [...params, ["n", randomBytes(16).toString("hex")], ["t", String(t)]].map(([k, v]) => `${k}=${v}`).join("&");
  const sig = createHmac("sha256", Buffer.from(secret, "utf8")).update(`${request}?${query}`).digest("hex");
  const response = await fetch(`${base}/v1/${request}?${query}&sig=${sig}`);
  const bytes = Buffer.from(await response.arrayBuffer());
  if (response.status !== 200) throw new Error(`${request}: HTTP ${response.status}`);
  if (response.headers.get("content-type") !== "image/png") throw new Error(`${request}: content-type is ${response.headers.get("content-type")}`);
  return { response, answer: JSON.parse(readPicture(bytes)) };
}

async function send(request, params, options) {
  return (await sendRaw(request, params, options)).answer;
}

function paeth(a, b, c) {
  const p = a + b - c;
  const pa = Math.abs(p - a);
  const pb = Math.abs(p - b);
  const pc = Math.abs(p - c);
  return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
}

/** The JSON text in an answer picture: 8-bit RGBA, 256 wide, alpha 255, a 4-byte length, the JSON, then zeros. */
function readPicture(png) {
  if (png.readUInt32BE(0) !== 0x89504e47) throw new Error("the answer is not a PNG");
  let at = 8;
  let width = 0;
  let height = 0;
  const idat = [];
  while (at < png.length) {
    const length = png.readUInt32BE(at);
    const type = png.toString("latin1", at + 4, at + 8);
    if (type === "IHDR") {
      width = png.readUInt32BE(at + 8);
      height = png.readUInt32BE(at + 12);
      if (png[at + 16] !== 8 || png[at + 17] !== 6 || png[at + 20] !== 0) throw new Error("the PNG is not 8-bit RGBA, not interlaced");
    } else if (type === "IDAT") idat.push(png.subarray(at + 8, at + 8 + length));
    else if (type === "IEND") break;
    at += 12 + length;
  }
  if (width !== 256) throw new Error(`the PNG is ${width} wide, not 256`);
  const raw = inflateSync(Buffer.concat(idat));
  const stride = width * 4;
  const pixels = Buffer.alloc(height * stride);
  for (let y = 0; y < height; y++) {
    const filter = raw[y * (stride + 1)];
    const line = raw.subarray(y * (stride + 1) + 1, (y + 1) * (stride + 1));
    for (let x = 0; x < stride; x++) {
      const left = x >= 4 ? pixels[y * stride + x - 4] : 0;
      const up = y > 0 ? pixels[(y - 1) * stride + x] : 0;
      const corner = x >= 4 && y > 0 ? pixels[(y - 1) * stride + x - 4] : 0;
      const predicted = [0, left, up, (left + up) >> 1, paeth(left, up, corner)][filter];
      if (predicted === undefined) throw new Error(`unknown PNG filter ${filter}`);
      pixels[y * stride + x] = (line[x] + predicted) & 0xff;
    }
  }
  const data = Buffer.alloc(width * height * 3);
  for (let p = 0, o = 0; p < pixels.length; p += 4) {
    if (pixels[p + 3] !== 255) throw new Error("a pixel's alpha is not 255");
    data[o++] = pixels[p];
    data[o++] = pixels[p + 1];
    data[o++] = pixels[p + 2];
  }
  const length = data.readUInt32BE(0);
  if (length > data.length - 4 || length > 2_097_152) throw new Error("the length in the picture does not fit");
  if (data.subarray(4 + length).some((b) => b !== 0)) throw new Error("the picture is not padded with zeros");
  return new TextDecoder("utf-8", { fatal: true }).decode(data.subarray(4, 4 + length));
}

// ---- Protocol helpers ----

const init = (w = ME) => send("session/init", [["w", w]]);
const claim = (mode, w = ME, change = ++u) =>
  send("session/claim", [
    ["w", w],
    ["u", String(change)],
    ["mode", mode],
  ]);

function cut(batch, size = 6000) {
  const text = b64url(JSON.stringify(batch));
  const pieces = [];
  for (let at = 0; at < text.length; at += size) pieces.push(text.slice(at, at + size));
  return pieces;
}

const pieceParams = (w, change, pieces, i) => [
  ["w", w],
  ["u", String(change)],
  ["i", String(i)],
  ["c", String(pieces.length)],
  ["d", pieces[i]],
];

/** Sends every piece but the last (up to 8 at a time), then the last. Returns the last answer, or the first refusal. */
async function pushPieces(pieces, { w = ME, change = ++u } = {}) {
  let refusal = null;
  for (let from = 0; from < pieces.length - 1 && refusal === null; from += 8) {
    const indexes = [];
    for (let i = from; i < Math.min(from + 8, pieces.length - 1); i++) indexes.push(i);
    const answers = await Promise.all(indexes.map((i) => send("records/push", pieceParams(w, change, pieces, i))));
    refusal = answers.find((a) => a.ok !== true || a.done !== false) ?? null;
  }
  return refusal ?? send("records/push", pieceParams(w, change, pieces, pieces.length - 1));
}

const push = (batch, options) => pushPieces(cut(batch), options);

async function pullAll() {
  const pages = [];
  const seqs = [];
  let a = "";
  let complete = null;
  for (let page = 0; page < 1000; page++) {
    const answer = await send("records/pull", [
      ["w", ME],
      ["a", a],
    ]);
    if (answer.ok !== true) throw new Error(`pull refused: ${JSON.stringify(answer)}`);
    pages.push(answer.records);
    seqs.push(answer.seq);
    complete = answer.complete;
    a = answer.next;
    if (a === "") return { pages, seqs, complete };
  }
  throw new Error("pull never ended");
}

const utf8 = (text) => Buffer.byteLength(text, "utf8");
const compareUtf8 = (a, b) => Buffer.compare(Buffer.from(a, "utf8"), Buffer.from(b, "utf8"));

// ---- Checks ----

function expectFields(answer, fields) {
  for (const [name, value] of Object.entries(fields)) {
    const actual = answer?.[name];
    const same = typeof value === "function" ? value(actual) : JSON.stringify(actual) === JSON.stringify(value);
    if (!same) throw new Error(`${name} is ${JSON.stringify(actual)}, expected ${typeof value === "function" ? value.name || "a match" : JSON.stringify(value)} in ${JSON.stringify(answer).slice(0, 300)}`);
  }
}
const isNumber = (v) => typeof v === "number" && Number.isFinite(v);
const isText = (v) => typeof v === "string";
const isBool = (v) => typeof v === "boolean";
const refused = (code) => ({ ok: false, code, error: isText });

async function check(name, run) {
  try {
    await run();
    console.log(`pass  ${name}`);
  } catch (error) {
    failures++;
    console.log(`FAIL  ${name}: ${error instanceof Error ? error.message : String(error)}`);
  }
}

async function main() {
  await check("session/init answers version 1", async () => {
    const { response, answer } = await sendRaw("session/init", [["w", ME]]);
    if (response.headers.get("cache-control") !== "no-store") throw new Error(`cache-control is ${response.headers.get("cache-control")}`);
    expectFields(answer, { ok: true, v: 1, service: isText, records: isNumber, bytes: isNumber, writer: isText, seq: isNumber, complete: isBool, now: isNumber });
    if (Math.abs(answer.now - Date.now()) > 60_000) throw new Error("the service's clock is more than a minute from this machine's");
    u = Math.max(Date.now(), answer.seq + 1);
  });

  await check("a wrong key is refused with auth", async () => {
    expectFields(await send("session/init", [["w", ME]], { secret: `${key}-wrong` }), refused("auth"));
  });

  await check("a clock more than five minutes off is refused with clock", async () => {
    expectFields(await send("session/init", [["w", ME]], { t: Date.now() - 6 * 60_000 }), refused("clock"));
    expectFields(await send("session/init", [["w", ME]], { t: Date.now() + 6 * 60_000 }), refused("clock"));
  });

  await check("bad parameters are refused with bad", async () => {
    expectFields(await send("session/init", [["w", "not-hex"]]), refused("bad"));
    expectFields(await send("session/init", []), refused("bad"));
    expectFields(await send("session/claim", [["w", ME], ["u", String(u + 1)], ["mode", "steal"]]), refused("bad"));
    expectFields(await send("records/pull", [["w", ME], ["a", "a"]]), refused("bad"));
  });

  await check("a change number more than five minutes ahead of the service's clock is refused with clock", async () => {
    const ahead = Date.now() + 10 * 60_000;
    expectFields(await claim("take", ME, ahead), refused("clock"));
    expectFields(await send("records/push", pieceParams(ME, ahead, cut({}), 0)), refused("clock"));
  });

  await check("session/claim reset empties the database and makes this script the writer", async () => {
    expectFields(await claim("reset"), { ok: true, records: 0, bytes: 0, writer: ME, seq: u, complete: false });
  });

  await check("session/claim with an old change number is refused with seq", async () => {
    expectFields(await claim("take", OTHER, u), { ...refused("seq"), seq: u });
  });

  await check("records/push applies a single piece and counts UTF-8 bytes", async () => {
    const change = ++u;
    const answer = await push({ put: [["superuser/records/ranks.a.json", '{"v":1,"name":"Zoë ✓"}'], ["superuser/a", "😀"]] }, { change });
    expectFields(answer, { ok: true, done: true, seq: change });
    expectFields(await init(), { records: 2, bytes: 25 + 4, seq: change });
  });

  await check("a replayed batch is refused with seq", async () => {
    const change = ++u;
    const pieces = cut({ put: [["superuser/b", "b"]] });
    expectFields(await pushPieces(pieces, { change }), { ok: true, done: true });
    expectFields(await pushPieces(pieces, { change }), { ...refused("seq"), seq: change });
  });

  await check("records/push joins pieces sent out of order and more than once", async () => {
    const body = `{"text":"${"Zoë ✓ ".repeat(2500)}"}`;
    const pieces = cut({ put: [["superuser/multi", body]] }, 1000);
    const change = ++u;
    const order = [2, 0, 1, 1, ...Array.from({ length: pieces.length - 4 }, (_, k) => k + 3), 0];
    for (const i of order) expectFields(await send("records/push", pieceParams(ME, change, pieces, i)), { ok: true, done: false });
    expectFields(await send("records/push", pieceParams(ME, change, pieces, pieces.length - 1)), { ok: true, done: true, seq: change });
    const pulled = (await pullAll()).pages.flat().find(([path]) => path === "superuser/multi");
    if (pulled?.[1] !== body) throw new Error("the record read back differs");
  });

  await check("the last piece with a piece missing is refused with pieces", async () => {
    const pieces = cut({ put: [["superuser/missing", "x".repeat(3000)]] }, 1000);
    const change = ++u;
    for (let i = 1; i < pieces.length - 1; i++) await send("records/push", pieceParams(ME, change, pieces, i));
    expectFields(await send("records/push", pieceParams(ME, change, pieces, pieces.length - 1)), refused("pieces"));
  });

  await check("a server that is not the writer is refused with writer", async () => {
    expectFields(await push({ put: [["superuser/c", "c"]] }, { w: OTHER }), { ...refused("writer"), writer: ME });
  });

  await check("session/claim take moves the writer and keeps the records", async () => {
    const before = await init();
    expectFields(await claim("take", OTHER), { ok: true, writer: OTHER, records: before.records });
    expectFields(await push({ put: [["superuser/c", "c"]] }), { ...refused("writer"), writer: OTHER });
    expectFields(await claim("take"), { ok: true, writer: ME });
  });

  await check("records/push deletes records", async () => {
    expectFields(await push({ del: ["superuser/b", "superuser/never-existed"] }), { ok: true, done: true });
    const paths = (await pullAll()).pages.flat().map(([path]) => path);
    if (paths.includes("superuser/b")) throw new Error("superuser/b is still there");
  });

  await check("complete is false after reset and true only after a batch with complete", async () => {
    expectFields(await init(), { complete: false });
    expectFields(await push({ put: [["superuser/d", "d"]], complete: true }), { ok: true, done: true });
    expectFields(await init(), { complete: true });
  });

  await check("a record over 1,000,000 bytes is refused with size", async () => {
    expectFields(await push({ put: [["superuser/huge", "✓".repeat(333_334)]] }), refused("size"));
  });

  await check("records/pull pages in path order with non-ASCII bodies, each carrying seq", async () => {
    expectFields(await claim("reset"), { ok: true, records: 0 });
    const put = [];
    for (let k = 0; k < 6; k++) put.push([`superuser/records/é${k}.json`, `{"k":${k},"t":"${"Zoë ✓ 😀 ".repeat(6000)}"}`]);
    put.push(["superuser/records/a.json", "{}"], ["superuser/zz/✓", ""]);
    expectFields(await push({ put: put.slice(0, 3) }), { ok: true, done: true });
    expectFields(await push({ put: put.slice(3), complete: true }), { ok: true, done: true });
    const { pages, seqs, complete } = await pullAll();
    if (complete !== true) throw new Error("complete is not true");
    const seq = (await init()).seq;
    if (seqs.some((s) => s !== seq)) throw new Error(`the pages carry seq ${JSON.stringify(seqs)}, the database's seq is ${seq}`);
    if (pages.length < 2) throw new Error(`only ${pages.length} page`);
    if (pages.some((page) => page.length === 0)) throw new Error("a page holds no record");
    const expected = [...put].sort(([a], [b]) => compareUtf8(a, b));
    if (JSON.stringify(pages.flat()) !== JSON.stringify(expected)) throw new Error("the records read back differ or are out of order");
    const total = put.reduce((n, [, body]) => n + utf8(body), 0);
    expectFields(await init(), { records: put.length, bytes: total });
  });

  // Leave the database empty and complete
  await check("cleanup leaves the database empty", async () => {
    expectFields(await claim("reset"), { ok: true });
    expectFields(await push({ complete: true }), { ok: true, done: true });
    expectFields(await init(), { records: 0, bytes: 0, complete: true, writer: ME });
  });
}

await main();
console.log(failures === 0 ? "All checks passed." : `${failures} check(s) failed.`);
process.exit(failures === 0 ? 0 : 1);
