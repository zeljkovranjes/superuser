// The network backend as a small server: node selfhosted/server.ts. Settings are in .env.example.

import { createServer } from "node:http";
import { createNetwork, type NetworkOptions } from "../src/route.ts";
import { tokenSecretOr } from "../src/token.ts";
import { ADAPTERS } from "./adapters.ts";

const MOST_BODY_BYTES = 600_000;

export async function serve(env: Record<string, string | undefined>, more: Partial<NetworkOptions> = {}) {
  const port = Number(env.PORT || 8080);
  const kind = env.DATABASE || "sqlite";
  const open = Object.hasOwn(ADAPTERS, kind) ? ADAPTERS[kind] : undefined;
  if (!open) throw new Error(`DATABASE is "${kind}". Known: ${Object.keys(ADAPTERS).join(", ")}.`);
  const base = (env.PUBLIC_URL || `http://localhost:${port}`).replace(/\/+$/, "");
  const network = createNetwork({
    store: await open(env.DATABASE_URL || ""),
    secrets: { ownerSteamId: env.OWNER_STEAM_ID || "", pairingSecret: env.PAIRING_SECRET || "", tokenSecret: tokenSecretOr(env.TOKEN_SECRET, env.PAIRING_SECRET || "") },
    mode: "self_hosted",
    base: () => base,
    ...more,
  });
  const origin = new URL(base).origin;

  const server = createServer(async (incoming, outgoing) => {
    try {
      const headers = new Headers();
      for (const [name, value] of Object.entries(incoming.headers)) if (value !== undefined) headers.set(name, String(value));
      const plain = incoming.method === "GET" || incoming.method === "HEAD";
      const body = plain ? undefined : await readAll(incoming);
      const response = await network(new Request(origin + incoming.url, { method: incoming.method, headers, body: body && new Uint8Array(body) }));
      const bytes = Buffer.from(await response.arrayBuffer());
      const cookies = response.headers.getSetCookie();
      const sent: Record<string, string | string[]> = Object.fromEntries(response.headers);
      if (cookies.length) sent["set-cookie"] = cookies;
      outgoing.writeHead(response.status, { ...sent, "content-length": String(bytes.length) });
      outgoing.end(bytes);
    } catch (error) {
      console.error(`request failed: ${error instanceof Error ? error.message : String(error)}`);
      if (!outgoing.headersSent) outgoing.writeHead(400);
      outgoing.end();
    }
  });
  await new Promise<void>((done, failed) => server.once("error", failed).listen(port, env.HOST || "0.0.0.0", () => done()));
  return { server, base };
}

async function readAll(incoming: AsyncIterable<Buffer>): Promise<Buffer> {
  const parts: Buffer[] = [];
  let size = 0;
  for await (const part of incoming) {
    size += part.length;
    if (size > MOST_BODY_BYTES) throw new Error("the body is too large");
    parts.push(part);
  }
  return Buffer.concat(parts);
}

if (import.meta.main) {
  const { server, base } = await serve(process.env);
  console.log(`Superuser network backend at ${base}`);
  for (const signal of ["SIGINT", "SIGTERM"] as const) process.on(signal, () => server.close(() => process.exit(0)).closeAllConnections());
}
