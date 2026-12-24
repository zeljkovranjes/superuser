// The network backend as a Cloudflare Worker.

import { createNetwork } from "../src/route.ts";
import { tokenSecretOr } from "../src/token.ts";
import { openD1 } from "./d1.ts";

export interface Bindings {
  DB: D1Database;
  OWNER_STEAM_ID?: string;
  PAIRING_SECRET?: string;
  /** Optional, see tokenSecretOr. */
  TOKEN_SECRET?: string;
  /** Optional: the address with its path when the Worker is served under one, e.g. "https://example.com/network". */
  PUBLIC_URL?: string;
}

// One for the life of the isolate, so that counted requests and derived tokens carry over between requests
let network: ((request: Request) => Promise<Response>) | null = null;

export default {
  fetch(request, env): Promise<Response> {
    network ??= createNetwork({
      store: openD1(env.DB),
      secrets: { ownerSteamId: env.OWNER_STEAM_ID ?? "", pairingSecret: env.PAIRING_SECRET ?? "", tokenSecret: tokenSecretOr(env.TOKEN_SECRET, env.PAIRING_SECRET ?? "") },
      mode: "cf_free",
      base: (asked) => env.PUBLIC_URL?.replace(/\/+$/, "") || new URL(asked.url).origin,
    });
    return network(request);
  },
} satisfies ExportedHandler<Bindings>;
