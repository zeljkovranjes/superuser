// Answers travel as PNG pictures: the only thing an s&box script can download (Texture.Load of an address).
// Layout: 256 pixels wide, RGBA with alpha always 255 (only red, green and blue carry data, 3 bytes a pixel, so no
// premultiplying can touch it), as many rows as the data needs. The data is a 4-byte big-endian length, then that many
// bytes of UTF-8 JSON, then zeros to the end of the last row.

export const WIDTH = 256;
const BYTES_PER_ROW = WIDTH * 3;

/** The pixel data (RGB bytes, row after row) holding `body`. */
export function frame(body: Uint8Array): { data: Uint8Array<ArrayBuffer>; rows: number } {
  const total = 4 + body.length;
  const rows = Math.max(1, Math.ceil(total / BYTES_PER_ROW));
  const data = new Uint8Array(rows * BYTES_PER_ROW);
  new DataView(data.buffer).setUint32(0, body.length);
  data.set(body, 4);
  return { data, rows };
}

const CRC_TABLE = (() => {
  const table = new Uint32Array(256);
  for (let n = 0; n < 256; n++) {
    let c = n;
    for (let k = 0; k < 8; k++) c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1;
    table[n] = c >>> 0;
  }
  return table;
})();

function crc32(bytes: Uint8Array): number {
  let c = 0xffffffff;
  for (let i = 0; i < bytes.length; i++) c = CRC_TABLE[(c ^ bytes[i]) & 0xff] ^ (c >>> 8);
  return (c ^ 0xffffffff) >>> 0;
}

function chunk(type: string, body: Uint8Array): Uint8Array<ArrayBuffer> {
  const out = new Uint8Array(12 + body.length);
  const view = new DataView(out.buffer);
  view.setUint32(0, body.length);
  for (let i = 0; i < 4; i++) out[4 + i] = type.charCodeAt(i);
  out.set(body, 8);
  view.setUint32(8 + body.length, crc32(out.subarray(4, 8 + body.length)));
  return out;
}

async function deflate(bytes: Uint8Array<ArrayBuffer>): Promise<Uint8Array<ArrayBuffer>> {
  // "deflate" in the Compression Streams standard is the zlib format PNG wants
  const stream = new Blob([bytes]).stream().pipeThrough(new CompressionStream("deflate"));
  return new Uint8Array(await new Response(stream).arrayBuffer());
}

/** A PNG picture holding `body` (UTF-8 JSON). */
export async function encode(body: Uint8Array): Promise<Uint8Array<ArrayBuffer>> {
  const { data, rows } = frame(body);
  // Each row: filter byte 0, then RGBA pixels
  const raw = new Uint8Array(rows * (1 + WIDTH * 4));
  let at = 0;
  let from = 0;
  for (let row = 0; row < rows; row++) {
    raw[at++] = 0;
    for (let x = 0; x < WIDTH; x++) {
      raw[at++] = data[from++];
      raw[at++] = data[from++];
      raw[at++] = data[from++];
      raw[at++] = 255;
    }
  }

  const header = new Uint8Array(13);
  const view = new DataView(header.buffer);
  view.setUint32(0, WIDTH);
  view.setUint32(4, rows);
  header[8] = 8; // bit depth
  header[9] = 6; // RGBA
  const parts = [
    new Uint8Array([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]),
    chunk("IHDR", header),
    chunk("IDAT", await deflate(raw)),
    chunk("IEND", new Uint8Array(0)),
  ];
  const out = new Uint8Array(parts.reduce((n, p) => n + p.length, 0));
  let offset = 0;
  for (const part of parts) {
    out.set(part, offset);
    offset += part.length;
  }
  return out;
}
