import { describe, expect, it } from "vitest";
import { readBatch } from "../src/batch";
import { encode, frame } from "../src/png";
import { hmacHex, verify } from "../src/sign";
import { decodeText, encodeText, utf8Bytes } from "../src/text";
import { pictureBytes, pixels, unpicture } from "./client";

const BATCH_JSON = '{"put":[["superuser/records/ranks.a.json","{\\"v\\":1,\\"name\\":\\"Zoë ✓\\"}"]],"del":["superuser/players/old.row"]}';
const BATCH_BASE64URL =
  "eyJwdXQiOltbInN1cGVydXNlci9yZWNvcmRzL3JhbmtzLmEuanNvbiIsIntcInZcIjoxLFwibmFtZVwiOlwiWm_DqyDinJNcIn0iXV0sImRlbCI6WyJzdXBlcnVzZXIvcGxheWVycy9vbGQucm93Il19";

describe("signature", () => {
  it("passes RFC 4231 test case 2", async () => {
    expect(await hmacHex("Jefe", "what do ya want for nothing?")).toBe("5bdcc146bf60754e6a042426089575c75a003f089d2739839dec58b964ec3843");
  });

  it("passes the shared session/init vector", async () => {
    const text = "session/init?w=00112233445566778899aabbccddeeff&n=0123456789abcdef0123456789abcdef&t=1797500000000";
    const sig = "2a31d501dddfc74c973f33bb21c81b56be8a1ebc0d89fe3bf10793e5242ac455";
    expect(await hmacHex("superuser-test-access-key-0001", text)).toBe(sig);
    expect(await verify("superuser-test-access-key-0001", text, sig)).toBe(true);
  });

  it("refuses a signature that differs in one digit, or made with another key", async () => {
    const text = "session/init?w=00112233445566778899aabbccddeeff&n=0123456789abcdef0123456789abcdef&t=1797500000000";
    expect(await verify("superuser-test-access-key-0001", text, "2a31d501dddfc74c973f33bb21c81b56be8a1ebc0d89fe3bf10793e5242ac454")).toBe(false);
    expect(await verify("superuser-test-access-key-0002", text, await hmacHex("superuser-test-access-key-0001", text))).toBe(false);
  });
});

describe("text", () => {
  it("passes the shared batch vector both ways", () => {
    expect(encodeText(BATCH_JSON)).toBe(BATCH_BASE64URL);
    expect(decodeText(BATCH_BASE64URL)).toBe(BATCH_JSON);
    const batch = readBatch(BATCH_BASE64URL);
    expect(batch).toEqual({
      put: [
        {
          path: "superuser/records/ranks.a.json",
          body: '{"v":1,"name":"Zoë ✓"}',
          size: 25,
          entry: JSON.stringify(["superuser/records/ranks.a.json", '{"v":1,"name":"Zoë ✓"}']),
          // UTF-8 bytes of the entry as a records/pull answer carries it (65 characters)
          wire: 68,
        },
      ],
      del: ["superuser/players/old.row"],
      complete: false,
    });
  });

  it("counts UTF-8 bytes", () => {
    for (const text of ["", "abc", "Zoë ✓", "😀 €", "日本語", "\u07ff\u0800\uffff"])
      expect(utf8Bytes(text)).toBe(new TextEncoder().encode(text).length);
  });

  it("refuses malformed base64url and UTF-8", () => {
    expect(decodeText("a")).toBeNull();
    expect(decodeText("ab+/")).toBeNull();
    expect(decodeText("_w")).toBeNull(); // 0xff is not UTF-8
  });
});

describe("batch", () => {
  const read = (value: unknown) => readBatch(encodeText(JSON.stringify(value)));

  it("refuses wrong shapes as bad", () => {
    for (const value of [[], "x", { put: {} }, { put: [["a"]] }, { put: [["", "b"]] }, { del: [1] }, { complete: 1 }, { other: [] }])
      expect(read(value)).toMatchObject({ ok: false, code: "bad" });
    expect(read({ put: [["a", "1"]], del: ["a"] })).toMatchObject({ ok: false, code: "bad" });
    expect(read({ put: [["a".repeat(513), "1"]] })).toMatchObject({ ok: false, code: "bad" });
    expect(read({ put: [["a", "\ud800"]] })).toMatchObject({ ok: false, code: "bad" });
  });

  it("refuses a body that could not be read back in one answer", () => {
    // 400,000 control characters: 400,000 bytes as text, 2,400,000 once written as JSON
    expect(read({ put: [["a", "\u0001".repeat(400_000)]] })).toMatchObject({ ok: false, code: "size" });
    expect(read({ put: [["a", "\u0001".repeat(300_000)]] })).toMatchObject({ put: [{ size: 300_000 }] });
  });

  it("refuses a body over 1,000,000 UTF-8 bytes", () => {
    expect(read({ put: [["a", "✓".repeat(333_334)]] })).toMatchObject({ ok: false, code: "size" });
    expect(read({ put: [["a", `${"✓".repeat(333_333)}a`]] })).toMatchObject({ put: [{ size: 1_000_000 }] });
  });
});

describe("png", () => {
  it("frames the shared answer vector", async () => {
    const json = new TextEncoder().encode('{"ok":true,"v":1}');
    const { data, rows } = frame(json);
    expect(rows).toBe(1);
    expect(Array.from(data.subarray(0, 8))).toEqual([0, 0, 0, 17, 123, 34, 111, 107]);
    expect(data.length).toBe(768);
    expect(data.subarray(21).every((b) => b === 0)).toBe(true);

    const png = await encode(json);
    const { width, rows: height } = await pixels(png);
    expect([width, height]).toEqual([256, 1]);
    expect(Array.from((await pictureBytes(png)).subarray(0, 21))).toEqual(Array.from(data.subarray(0, 21)));
    expect(await unpicture(png)).toBe('{"ok":true,"v":1}');
  });

  it("adds rows as needed", async () => {
    const text = JSON.stringify({ ok: true, text: "é".repeat(1000) });
    const png = await encode(new TextEncoder().encode(text));
    expect((await pixels(png)).rows).toBe(Math.ceil((4 + new TextEncoder().encode(text).length) / 768));
    expect(await unpicture(png)).toBe(text);
  });
});
