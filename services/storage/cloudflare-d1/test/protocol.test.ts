import { env } from "cloudflare:workers";
import { beforeEach, describe, expect, it } from "vitest";
import { MOST_ENTRY_BYTES } from "../src/batch";
import * as store from "../src/store";
import { decodeText, encodeText } from "../src/text";
import { cut, fetchWorker, KEY, ORIGIN, pushPieces, randomHex, send, signedAddress, unpicture } from "./client";

const W = randomHex();
const OTHER = randomHex();
let u = Date.now();
const next = () => ++u;

const init = () => send("session/init", [["w", W]]);
const claim = (mode: string, w = W, change = next()) =>
  send("session/claim", [
    ["w", w],
    ["u", String(change)],
    ["mode", mode],
  ]);
const push = (batch: unknown, w = W, change = next()) => pushPieces(w, change, cut(batch));

async function pullAll(): Promise<{ pages: [string, string][][]; complete: boolean }> {
  const pages: [string, string][][] = [];
  let a = "";
  let complete = true;
  for (let page = 0; page < 100; page++) {
    const answer = await send("records/pull", [
      ["w", W],
      ["a", a],
    ]);
    expect(answer.ok).toBe(true);
    pages.push(answer.records);
    complete = answer.complete;
    a = answer.next;
    if (a === "") break;
  }
  return { pages, complete };
}

beforeEach(async () => {
  expect(await claim("reset")).toMatchObject({ ok: true, records: 0, writer: W, complete: false });
});

describe("answers", () => {
  it("answers session/init", async () => {
    const answer = await init();
    expect(answer).toEqual({
      ok: true,
      v: 1,
      service: "Cloudflare D1",
      records: 0,
      bytes: 0,
      writer: W,
      seq: u,
      complete: false,
      now: expect.any(Number),
    });
    expect(Math.abs(answer.now - Date.now())).toBeLessThan(60_000);
  });

  it("answers refusals as HTTP 200 PNG with no-store", async () => {
    const response = await fetchWorker(await signedAddress("session/init", [["w", W]], { key: "a-wrong-key-of-enough-length" }));
    expect(response.status).toBe(200);
    expect(response.headers.get("content-type")).toBe("image/png");
    expect(response.headers.get("cache-control")).toBe("no-store");
  });

  it("accepts a path prefix before /v1/", async () => {
    const answer = await send("session/init", [["w", W]], { address: `${ORIGIN}/some/prefix` });
    expect(answer).toMatchObject({ ok: true, v: 1 });
  });

  it("serves the start page on GET only, and 404 for anything else", async () => {
    const home = await fetchWorker(`${ORIGIN}/`);
    expect(home.status).toBe(200);
    expect(home.headers.get("content-type")).toBe("text/html; charset=utf-8");
    expect(home.headers.get("cache-control")).toBe("no-store");
    const html = await home.text();
    expect(html).toContain("This storage service is running.");
    expect(html).toContain("<p>An access key is set.</p>");
    expect(html).toContain(`<code>${ORIGIN}</code>`);
    expect(html).not.toContain(KEY);
    expect(html).not.toContain("<form");

    for (const ACCESS_KEY of [undefined, "x".repeat(31)])
      expect(await (await fetchWorker(`${ORIGIN}/`, { ACCESS_KEY })).text()).toContain(
        "The <code>ACCESS_KEY</code> secret is missing or is not 32 to 128 letters",
      );

    const prefixed = await fetchWorker(`${ORIGIN}/storage/`, { PREFIX: "/storage" });
    expect(await prefixed.text()).toContain(`<code>${ORIGIN}/storage</code>`);

    for (const path of ["/storage", "/favicon.ico", "/v1/", "/v1/session/other", "/v2/session/init"]) {
      const response = await fetchWorker(`${ORIGIN}${path}`);
      expect(response.status).toBe(404);
      expect(response.headers.get("content-type")).toBe("text/plain; charset=utf-8");
    }
    expect((await fetchWorker(await signedAddress("session/init", [["w", W]]), {}, { method: "POST" })).status).toBe(404);
    for (const method of ["POST", "PUT"]) expect((await fetchWorker(`${ORIGIN}/`, {}, { method })).status).toBe(404);
  });
});

describe("access key", () => {
  const requests = (): [string, [string, string][]][] => [
    ["session/init", [["w", W]]],
    ["session/claim", [["w", W], ["u", String(next())], ["mode", "take"]]],
    ["records/push", [["w", W], ["u", String(next())], ["i", "0"], ["c", "1"], ["d", "e30"]]],
    ["records/pull", [["w", W], ["a", ""]]],
  ];

  it("answers setup to every request while ACCESS_KEY is missing, too short, too long or has other characters", async () => {
    for (const ACCESS_KEY of [undefined, "", "x".repeat(31), "x".repeat(129), `${"x".repeat(31)} y`, `${"x".repeat(32)}"`]) {
      for (const [request, params] of requests()) {
        const answer = await send(request, params, { key: ACCESS_KEY || KEY, bindings: { ACCESS_KEY } });
        expect(answer, `${request} ${ACCESS_KEY?.length}`).toMatchObject({ ok: false, code: "setup", error: expect.stringContaining("32 to 128") });
      }
    }
  });

  it("works with a key of 32 characters", async () => {
    const key = "k".repeat(32);
    expect(await send("session/init", [["w", W]], { key, bindings: { ACCESS_KEY: key } })).toMatchObject({ ok: true, v: 1 });
    expect(await send("session/init", [["w", W]], { bindings: { ACCESS_KEY: key } })).toMatchObject({ ok: false, code: "auth" });
  });

  it("does not touch the database before the signature is checked", async () => {
    for (const options of [{ key: "a-wrong-key-a-wrong-key-a-wrong-key" }, { t: Date.now() - 10 * 60_000 }, {}]) {
      const counted = countingDb(env.DB);
      const address = await signedAddress("session/init", [["w", W]], options);
      const tampered = "key" in options || "t" in options ? address : address.replace(/sig=[0-9a-f]+$/, `sig=${"0".repeat(64)}`);
      await fetchWorker(tampered, { DB: counted.db });
      expect(counted.queries(), JSON.stringify(options)).toBe(0);
    }
    const missing = countingDb(env.DB);
    await fetchWorker(await signedAddress("session/init", [["w", W]]), { DB: missing.db, ACCESS_KEY: undefined });
    expect(missing.queries()).toBe(0);
  });
});

describe("refusals before the database", () => {

  it("refuses a wrong key, a changed address and an unsigned request", async () => {
    expect(await send("session/init", [["w", W]], { key: "superuser-test-access-key-0002" })).toMatchObject({ ok: false, code: "auth" });

    const address = await signedAddress("session/init", [["w", W]]);
    const changed = await fetchWorker(address.replace(`w=${W}`, `w=${OTHER}`));
    expect(changed.status).toBe(200);
    const upper = address.replace(/sig=([0-9a-f]+)$/, (_, sig: string) => `sig=${sig.toUpperCase()}`);
    const unsigned = address.replace(/&sig=.*$/, "");
    for (const [target, code] of [
      [changed, "auth"],
      [await fetchWorker(upper), "auth"],
      [await fetchWorker(unsigned), "bad"],
    ] as const) {
      const answer = JSON.parse((await unpicture(new Uint8Array(await target.arrayBuffer())))!);
      expect(answer).toMatchObject({ ok: false, code });
    }
    // The same request signed for another request name
    const init = await signedAddress("session/init", [["w", W]]);
    const asPull = await fetchWorker(init.replace("/v1/session/init?", "/v1/records/pull?"));
    expect(JSON.parse((await unpicture(new Uint8Array(await asPull.arrayBuffer())))!)).toMatchObject({ code: "auth" });
  });

  it("refuses a clock more than five minutes off", async () => {
    expect(await send("session/init", [["w", W]], { t: Date.now() - 5 * 60_000 - 5000 })).toMatchObject({ ok: false, code: "clock" });
    expect(await send("session/init", [["w", W]], { t: Date.now() + 5 * 60_000 + 5000 })).toMatchObject({ ok: false, code: "clock" });
    expect(await send("session/init", [["w", W]], { t: Date.now() - 4 * 60_000 })).toMatchObject({ ok: true });
  });

  it("refuses bad parameters", async () => {
    const bad = [
      ["session/init", [["w", "xyz"]]],
      ["session/init", [["w", `${W}0`]]],
      ["session/init", []],
      ["session/init", [["w", W], ["x", "1"]]],
      ["session/init", [["w", W], ["w", W]]],
      ["session/init", [["w", `${W.slice(0, 30)}.0`]]],
      ["session/claim", [["w", W], ["u", String(next())], ["mode", "steal"]]],
      ["session/claim", [["w", W], ["u", "-1"], ["mode", "take"]]],
      ["session/claim", [["w", W], ["u", "99999999999999999"], ["mode", "take"]]],
      ["records/push", [["w", W], ["u", String(next())], ["i", "0"], ["c", "0"], ["d", "e30"]]],
      ["records/push", [["w", W], ["u", String(next())], ["i", "1"], ["c", "1"], ["d", "e30"]]],
      ["records/push", [["w", W], ["u", String(next())], ["i", "0"], ["c", "1"], ["d", ""]]],
      ["records/push", [["w", W], ["u", String(next())], ["i", "0"], ["c", "2"], ["d", "A".repeat(6001)]]],
      ["records/push", [["w", W], ["u", String(next())], ["i", "0"], ["c", "1"], ["d", "e30x"]]],
      ["records/push", [["w", W], ["u", String(next())], ["i", "0"], ["c", "1"], ["d", encodeText("[]")]]],
      ["records/pull", [["w", W], ["a", "a"]]],
      ["records/pull", [["w", W], ["a", encodeText("x".repeat(513))]]],
    ] as [string, [string, string][]][];
    for (const [request, params] of bad) expect(await send(request, params), `${request} ${JSON.stringify(params)}`).toMatchObject({ ok: false, code: "bad" });
    expect(await send("records/push", [["w", W], ["u", String(next())], ["i", "0"], ["c", "401"], ["d", "e30"]])).toMatchObject({
      ok: false,
      code: "size",
    });
  });
});

describe("claims", () => {
  it("takes and resets", async () => {
    expect(await push({ put: [["superuser/a", "1"]] })).toMatchObject({ ok: true, done: true });
    const take = await claim("take", OTHER);
    expect(take).toMatchObject({ ok: true, writer: OTHER, records: 1, bytes: 1, seq: u });
    expect(await push({ put: [["superuser/b", "2"]] })).toMatchObject({ ok: false, code: "writer", writer: OTHER });

    const reset = await claim("reset");
    expect(reset).toMatchObject({ ok: true, writer: W, records: 0, bytes: 0, complete: false, seq: u });
  });

  it("refuses a claim that is not newer than seq", async () => {
    const seq = u;
    expect(await claim("take", OTHER, seq)).toEqual({ ok: false, code: "seq", error: expect.any(String), seq });
    expect(await claim("take", OTHER, seq - 1000)).toMatchObject({ ok: false, code: "seq", seq });
    expect((await init()).writer).toBe(W);
  });
});

describe("pushes", () => {
  it("applies a single-piece batch and counts UTF-8 bytes", async () => {
    const change = next();
    expect(await push({ put: [["superuser/records/ranks.a.json", '{"v":1,"name":"Zoë ✓"}']] }, W, change)).toEqual({
      ok: true,
      done: true,
      seq: change,
    });
    expect(await init()).toMatchObject({ records: 1, bytes: 25, seq: change });
  });

  it("joins pieces sent out of order and more than once", async () => {
    const body = `{"text":"${"Zoë ✓ ".repeat(3000)}"}`;
    const pieces = cut({ put: [["superuser/a", body], ["superuser/b", "b"]] }, 1000);
    expect(pieces.length).toBeGreaterThan(5);
    const change = next();
    const piece = (i: number): [string, string][] => [
      ["w", W],
      ["u", String(change)],
      ["i", String(i)],
      ["c", String(pieces.length)],
      ["d", pieces[i]],
    ];
    for (const i of [3, 0, 1, 1, 4, 2, 3, ...Array.from({ length: pieces.length - 6 }, (_, k) => k + 5)])
      expect(await send("records/push", piece(i))).toEqual({ ok: true, done: false });
    expect(await send("records/push", piece(pieces.length - 1))).toEqual({ ok: true, done: true, seq: change });
    const { pages } = await pullAll();
    expect(pages.flat()).toEqual([
      ["superuser/a", body],
      ["superuser/b", "b"],
    ]);
  });

  it("refuses the last piece while an earlier piece is missing, and applies it once the piece arrives", async () => {
    const pieces = cut({ put: [["superuser/a", "x".repeat(5000)]] }, 1000);
    const change = next();
    const piece = (i: number): [string, string][] => [
      ["w", W],
      ["u", String(change)],
      ["i", String(i)],
      ["c", String(pieces.length)],
      ["d", pieces[i]],
    ];
    for (let i = 1; i < pieces.length - 1; i++) await send("records/push", piece(i));
    expect(await send("records/push", piece(pieces.length - 1))).toMatchObject({ ok: false, code: "pieces" });
    expect((await init()).records).toBe(0);
    await send("records/push", piece(0));
    expect(await send("records/push", piece(pieces.length - 1))).toMatchObject({ ok: true, done: true });
  });

  it("drops pieces of an older unfinished batch", async () => {
    const old = next();
    await send("records/push", [["w", W], ["u", String(old)], ["i", "0"], ["c", "2"], ["d", "AAAA"]]);
    const pieces = cut({ put: [["superuser/a", "1"]] }, 10);
    expect(await pushPieces(W, next(), pieces)).toMatchObject({ ok: true, done: true });
    // The old batch's piece is gone: its last piece is now also refused as an old change
    expect(await send("records/push", [["w", W], ["u", String(old)], ["i", "1"], ["c", "2"], ["d", "AAAA"]])).toMatchObject({ code: "seq" });
    expect(await env.DB.prepare("SELECT COUNT(*) AS n FROM pieces").first("n")).toBe(0);
  });

  it("refuses a replayed batch", async () => {
    const change = next();
    const pieces = cut({ put: [["superuser/a", "1"]] });
    expect(await pushPieces(W, change, pieces)).toMatchObject({ ok: true, done: true, seq: change });
    expect(await pushPieces(W, change, pieces)).toEqual({ ok: false, code: "seq", error: expect.any(String), seq: change });
    expect(await pushPieces(W, change - 1, pieces)).toMatchObject({ ok: false, code: "seq", seq: change });
  });

  it("refuses a server that is not the writer", async () => {
    expect(await push({ put: [["superuser/a", "1"]] }, OTHER)).toEqual({ ok: false, code: "writer", error: expect.any(String), writer: W });
    expect((await init()).records).toBe(0);
  });

  it("deletes records", async () => {
    await push({ put: [["superuser/a", "1"], ["superuser/b", "22"], ["superuser/c", "333"]] });
    expect(await push({ put: [["superuser/d", "4444"]], del: ["superuser/b", "superuser/missing"] })).toMatchObject({ done: true });
    expect(await init()).toMatchObject({ records: 3, bytes: 8 });
    expect((await pullAll()).pages.flat().map(([path]) => path)).toEqual(["superuser/a", "superuser/c", "superuser/d"]);
  });

  it("replaces a record's body", async () => {
    await push({ put: [["superuser/a", "first"]] });
    await push({ put: [["superuser/a", "second ✓"]] });
    expect(await init()).toMatchObject({ records: 1, bytes: 10 });
    expect((await pullAll()).pages.flat()).toEqual([["superuser/a", "second ✓"]]);
  });

  it("sets complete only with the complete flag", async () => {
    await push({ put: [["superuser/a", "1"]] });
    expect((await init()).complete).toBe(false);
    expect((await pullAll()).complete).toBe(false);
    await push({ put: [["superuser/b", "2"]], complete: true });
    expect((await init()).complete).toBe(true);
    expect((await pullAll()).complete).toBe(true);
    await push({ del: ["superuser/b"] });
    expect((await init()).complete).toBe(true);
  });

  it("refuses a record over 1,000,000 bytes and keeps one of exactly 1,000,000", async () => {
    expect(await push({ put: [["superuser/big", "✓".repeat(333_334)]] })).toMatchObject({ ok: false, code: "size" });
    expect((await init()).records).toBe(0);
    const body = `${"✓".repeat(333_333)}a`;
    expect(await push({ put: [["superuser/big", body], ["superuser/small", "s"]] })).toMatchObject({ ok: true, done: true });
    expect(await init()).toMatchObject({ records: 2, bytes: 1_000_001 });
    const { pages } = await pullAll();
    expect(pages.map((page) => page.length)).toEqual([1, 1]);
    expect(pages[0][0][1]).toBe(body);
  });

  it("writes hundreds of records with a few queries", async () => {
    const put = Array.from({ length: 600 }, (_, k) => [`superuser/players/${String(k).padStart(4, "0")}.row`, `{"n":${k},"name":"Zoë ✓"}`]);
    const counted = countingDb(env.DB);
    const pieces = cut({ put });
    const change = next();
    const params = (i: number): [string, string][] => [
      ["w", W],
      ["u", String(change)],
      ["i", String(i)],
      ["c", String(pieces.length)],
      ["d", pieces[i]],
    ];
    for (let i = 0; i < pieces.length - 1; i++) await send("records/push", params(i));
    expect(await send("records/push", params(pieces.length - 1), { bindings: { DB: counted.db } })).toMatchObject({ done: true });
    expect(counted.queries()).toBeLessThanOrEqual(10);

    const initCount = countingDb(env.DB);
    expect(await send("session/init", [["w", W]], { bindings: { DB: initCount.db } })).toMatchObject({ records: 600 });
    expect(initCount.queries()).toBe(1);
  });
});

describe("pulls", () => {
  it("pages in path order with non-ASCII bodies", async () => {
    const put: [string, string][] = [];
    for (let k = 0; k < 7; k++) put.push([`superuser/records/é${k}.json`, `{"k":${k},"text":"${"Zoë ✓ 😀 ".repeat(5000)}"}`]);
    put.push(["superuser/records/a.json", "{}"]);
    put.push(["superuser/zz/✓", ""]);
    expect(await push({ put: put.slice(0, 4) })).toMatchObject({ done: true });
    expect(await push({ put: put.slice(4), complete: true })).toMatchObject({ done: true });

    const { pages, complete } = await pullAll();
    expect(complete).toBe(true);
    expect(pages.length).toBeGreaterThan(2);
    for (const page of pages) expect(page.length).toBeGreaterThan(0);
    const sorted = [...put].sort(([a], [b]) => compareUtf8(a, b));
    expect(pages.flat()).toEqual(sorted);
    for (const page of pages) {
      const wire = page.reduce((n, record) => n + new TextEncoder().encode(JSON.stringify(record)).length, 0);
      expect(page.length === 1 || wire <= 200_000).toBe(true);
    }
  });

  it("continues after the path in a and ends with an empty next", async () => {
    await push({ put: [["superuser/a", "1"], ["superuser/b", "2"], ["superuser/c", "3"]] });
    const answer = await send("records/pull", [
      ["w", W],
      ["a", encodeText("superuser/a")],
    ]);
    expect(answer).toEqual({ ok: true, complete: false, seq: u, records: [["superuser/b", "2"], ["superuser/c", "3"]], next: "" });
    const empty = await send("records/pull", [
      ["w", OTHER],
      ["a", encodeText("superuser/c")],
    ]);
    expect(empty).toEqual({ ok: true, complete: false, seq: u, records: [], next: "" });
    expect(decodeText(encodeText("superuser/c"))).toBe("superuser/c");
  });
});

describe("change numbers ahead of the clock", () => {
  it("refuses u more than five minutes ahead of the service's clock with clock", async () => {
    const ahead = Date.now() + 5 * 60_000 + 30_000;
    expect(await claim("take", W, ahead)).toMatchObject({ ok: false, code: "clock", error: expect.stringContaining("too far in the future") });
    const piece: [string, string][] = [["w", W], ["u", String(ahead)], ["i", "0"], ["c", "1"], ["d", encodeText("{}")]];
    expect(await send("records/push", piece)).toMatchObject({ ok: false, code: "clock" });
    expect((await init()).seq).toBe(u);

    const near = Date.now() + 4 * 60_000;
    expect(await claim("take", W, near)).toMatchObject({ ok: true, seq: near });
    u = near; // later tests continue from here
  });
});

describe("stored pieces", () => {
  it("keeps a piece only for the writer, for a change newer than seq, while no newer upload has pieces", async () => {
    const pieces = () => env.DB.prepare("SELECT u, i FROM pieces ORDER BY u, i").all().then((r) => r.results);
    expect(await store.savePiece(env.DB, OTHER, next(), 0, "AAAA")).toBe(false);
    expect(await store.savePiece(env.DB, W, u - 1000, 0, "AAAA")).toBe(false);
    expect(await pieces()).toEqual([]);

    const older = next();
    const newer = next();
    expect(await store.savePiece(env.DB, W, newer, 0, "BBBB")).toBe(true);
    expect(await store.savePiece(env.DB, W, older, 0, "AAAA")).toBe(false);
    expect(await pieces()).toEqual([{ u: newer, i: 0 }]);
    // The same refusals through the protocol: a newer upload's pieces answer seq with the database's seq
    const seq = (await init()).seq;
    const piece = (change: number, i: number, c: number): [string, string][] => [["w", W], ["u", String(change)], ["i", String(i)], ["c", String(c)], ["d", encodeText("{}")]];
    expect(await send("records/push", piece(older, 0, 2))).toEqual({ ok: false, code: "seq", error: expect.any(String), seq });
    expect(await send("records/push", piece(older, 0, 1))).toMatchObject({ ok: false, code: "seq", seq });
    expect(await pieces()).toEqual([{ u: newer, i: 0 }]);

    expect(await store.savePiece(env.DB, W, newer + 1, 0, "CCCC")).toBe(true);
    expect(await pieces()).toEqual([{ u: newer + 1, i: 0 }]);
    u = newer + 1;
  });

  it("applies nothing for a writer that lost the database between the check and the transaction", async () => {
    const batch = { put: [], del: [], complete: true };
    expect(await store.apply(env.DB, OTHER, next(), batch)).toBe(false);
    expect((await init()).complete).toBe(false);
    expect(await store.apply(env.DB, W, next(), batch)).toBe(true);
    expect((await init()).complete).toBe(true);
  });
});

describe("U+0000", () => {
  it("refuses U+0000 in paths and bodies", async () => {
    expect(await push({ put: [["superuser/a\u0000b", "1"]] })).toMatchObject({ ok: false, code: "bad" });
    expect(await push({ put: [["superuser/a", "1\u00002"]] })).toMatchObject({ ok: false, code: "bad" });
    expect(await push({ del: ["superuser/\u0000"] })).toMatchObject({ ok: false, code: "bad" });
    expect(await send("records/pull", [["w", W], ["a", encodeText("superuser/\u0000")]])).toMatchObject({ ok: false, code: "bad" });
    expect((await init()).records).toBe(0);
  });
});

describe("answer size", () => {
  const answerBytes = (answer: unknown) => new TextEncoder().encode(JSON.stringify(answer)).length;

  it("keeps every page within the budget with 1,000 records of 500-character non-ASCII paths", async () => {
    const put: [string, string][] = Array.from({ length: 1000 }, (_, k) => [
      `${String(k).padStart(4, "0")}${"✓".repeat(496)}`,
      "\u0001".repeat(300),
    ]);
    for (let from = 0; from < 1000; from += 250) expect(await push({ put: put.slice(from, from + 250) })).toMatchObject({ done: true });
    let a = "";
    let total = 0;
    for (let page = 0; page < 100 && (page === 0 || a !== ""); page++) {
      const answer = await send("records/pull", [["w", W], ["a", a]]);
      expect(answer.seq).toBe(u);
      const wire = answer.records.reduce((n: number, record: [string, string]) => n + answerBytes(record), 0);
      expect(answer.records.length).toBeGreaterThan(0);
      expect(wire).toBeLessThanOrEqual(200_000);
      expect(answerBytes(answer)).toBeLessThan(200_000 + 4000);
      total += answer.records.length;
      a = answer.next;
    }
    expect(a).toBe("");
    expect(total).toBe(1000);
  });

  it("answers a record at the 2,000,000-byte entry limit in one answer under 2,097,152 bytes", async () => {
    const path = "✓".repeat(512);
    // ["path","body"]: 2 + 1,536 + 3 + 6 per control character + 1 + 2 bytes
    const body = `${"\u0001".repeat(333_076)}a`;
    const entry = JSON.stringify([path, body]);
    expect(new TextEncoder().encode(entry).length).toBe(MOST_ENTRY_BYTES);
    const put = (p: string, b: string) => {
      const e = JSON.stringify([p, b]);
      return { path: p, body: b, size: new TextEncoder().encode(b).length, entry: e, wire: new TextEncoder().encode(e).length };
    };
    expect(await store.apply(env.DB, W, next(), { put: [put(path, body), put(`${path}x`, "after")], del: [], complete: true })).toBe(true);
    const first = await send("records/pull", [["w", W], ["a", ""]]);
    expect(first.records).toEqual([[path, body]]);
    expect(first.next).toBe(encodeText(path));
    expect(answerBytes(first)).toBeLessThanOrEqual(2_097_152);
    const second = await send("records/pull", [["w", W], ["a", first.next]]);
    expect(second).toMatchObject({ records: [[`${path}x`, "after"]], next: "", seq: u, complete: true });
  });
});

function compareUtf8(a: string, b: string): number {
  const x = new TextEncoder().encode(a);
  const y = new TextEncoder().encode(b);
  for (let i = 0; i < Math.min(x.length, y.length); i++) if (x[i] !== y[i]) return x[i] - y[i];
  return x.length - y.length;
}

/** `db` counting the queries it runs (each statement of a batch is one). */
function countingDb(db: D1Database): { db: D1Database; queries: () => number } {
  let queries = 0;
  const real = new WeakMap<object, D1PreparedStatement>();
  const wrap = (statement: D1PreparedStatement): D1PreparedStatement => {
    const wrapper = new Proxy(statement, {
      get(target, name) {
        if (name === "bind") return (...values: unknown[]) => wrap(target.bind(...values));
        if (name === "first" || name === "all" || name === "run" || name === "raw") {
          return (...args: unknown[]) => {
            queries++;
            return (target[name] as (...a: unknown[]) => unknown).apply(target, args);
          };
        }
        const value = Reflect.get(target, name, target);
        return typeof value === "function" ? value.bind(target) : value;
      },
    });
    real.set(wrapper, statement);
    return wrapper;
  };
  const counted = new Proxy(db, {
    get(target, name) {
      if (name === "prepare") return (sql: string) => wrap(target.prepare(sql));
      if (name === "batch") {
        return (statements: D1PreparedStatement[]) => {
          queries += statements.length;
          return target.batch(statements.map((s) => real.get(s) ?? s));
        };
      }
      const value = Reflect.get(target, name, target);
      return typeof value === "function" ? value.bind(target) : value;
    },
  });
  return { db: counted, queries: () => queries };
}
