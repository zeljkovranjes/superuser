// Text helpers: base64url without padding, UTF-8 sizes.

const fatal = new TextDecoder("utf-8", { fatal: true, ignoreBOM: true });
const encoder = new TextEncoder();

/** The bytes in base64url `text` (no padding), or null when it isn't base64url. */
export function fromBase64Url(text: string): Uint8Array | null {
  if (text.length % 4 === 1) return null;
  try {
    return Uint8Array.fromBase64(text, { alphabet: "base64url" });
  } catch {
    return null;
  }
}

/** The UTF-8 text in base64url `text`, or null when either is malformed. */
export function decodeText(text: string): string | null {
  const bytes = fromBase64Url(text);
  if (bytes === null) return null;
  try {
    return fatal.decode(bytes);
  } catch {
    return null;
  }
}

/** `text` as base64url of its UTF-8, without padding. */
export function encodeText(text: string): string {
  return encoder.encode(text).toBase64({ alphabet: "base64url", omitPadding: true });
}

/** The size of well-formed `text` in UTF-8 bytes. */
export function utf8Bytes(text: string): number {
  let n = text.length;
  for (let i = 0; i < text.length; i++) {
    const c = text.charCodeAt(i);
    if (c < 0x80) continue;
    if (c < 0x800) {
      n += 1;
    } else {
      n += 2;
      if (c >= 0xd800 && c <= 0xdbff) i++; // a surrogate pair: 2 code units already counted, 4 bytes in all
    }
  }
  return n;
}

/** Whether `text` is well-formed and holds no U+0000. */
export function isCleanText(text: string): boolean {
  return text.isWellFormed() && !text.includes("\0");
}

/** Whether `path` is a record path: 1 to 512 characters of well-formed text without U+0000. */
export function isPath(path: unknown): path is string {
  return typeof path === "string" && path.length > 0 && path.length <= 512 && isCleanText(path);
}
