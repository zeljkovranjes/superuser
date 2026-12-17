// Request signatures: lowercase hex HMAC-SHA256 of "{request}?{query before &sig=}", keyed with the access key.

const encoder = new TextEncoder();
let cached: { secret: string; key: Promise<CryptoKey> } | null = null;

function hmacKey(secret: string): Promise<CryptoKey> {
  if (cached?.secret !== secret) {
    const key = crypto.subtle.importKey("raw", encoder.encode(secret), { name: "HMAC", hash: "SHA-256" }, false, ["sign"]);
    cached = { secret, key };
  }
  return cached.key;
}

/** The HMAC-SHA256 of `text` keyed with `secret`, as 32 bytes. */
export async function hmac(secret: string, text: string): Promise<Uint8Array> {
  return new Uint8Array(await crypto.subtle.sign("HMAC", await hmacKey(secret), encoder.encode(text)));
}

/** The HMAC-SHA256 of `text` keyed with `secret`, as 64 lowercase hex digits. */
export async function hmacHex(secret: string, text: string): Promise<string> {
  return Array.from(await hmac(secret, text), (b) => b.toString(16).padStart(2, "0")).join("");
}

/** Whether `signature` (64 lowercase hex digits, checked by the caller) signs `text`. Takes the same time either way. */
export async function verify(secret: string, text: string, signature: string): Promise<boolean> {
  const mac = await hmac(secret, text);
  let diff = 0;
  for (let i = 0; i < 32; i++) diff |= mac[i] ^ parseInt(signature.substring(i * 2, i * 2 + 2), 16);
  return diff === 0;
}
