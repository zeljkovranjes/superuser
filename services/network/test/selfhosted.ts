// The self-hosted server with the stand-in Steam (test/steam.ts), for whole runs on this machine: npm run dev:selfhosted

import { serve } from "../selfhosted/server.ts";
import { STEAM } from "../src/steam.ts";

const defaults = { OWNER_STEAM_ID: "76561198000000001", PAIRING_SECRET: "pairing-secret-for-tests", TOKEN_SECRET: "token-secret-for-tests-0123456789abcdef", PORT: "8080", DATABASE_URL: "test.db" };
const { base } = await serve({ ...defaults, ...process.env }, { steam: { ...STEAM, endpoint: process.env.TEST_STEAM || "http://localhost:8390/openid/login" } });
console.log(`Test network at ${base}`);
