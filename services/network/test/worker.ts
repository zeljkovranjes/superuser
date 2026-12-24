// The Worker with the stand-in Steam (test/steam.ts), for whole runs on this machine: npm run dev:cloudflare

import { openD1 } from "../cloudflare/src/d1.ts";
import { createNetwork } from "../src/route.ts";
import { STEAM } from "../src/steam.ts";

interface Env {
  DB: Parameters<typeof openD1>[0];
  OWNER_STEAM_ID: string;
  PAIRING_SECRET: string;
  TOKEN_SECRET: string;
  TEST_STEAM: string;
}
let network: ((request: Request) => Promise<Response>) | null = null;

export default {
  fetch(request: Request, env: Env): Promise<Response> {
    network ??= createNetwork({
      store: openD1(env.DB),
      secrets: { ownerSteamId: env.OWNER_STEAM_ID, pairingSecret: env.PAIRING_SECRET, tokenSecret: env.TOKEN_SECRET },
      mode: "cf_free",
      base: (asked) => new URL(asked.url).origin,
      steam: { ...STEAM, endpoint: env.TEST_STEAM },
    });
    return network(request);
  },
};
