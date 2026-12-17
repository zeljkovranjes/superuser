import { applyD1Migrations } from "cloudflare:test";
import { env } from "cloudflare:workers";

// Applies only the migrations not applied yet, so it is safe to run before every test file.
await applyD1Migrations(env.DB, env.TEST_MIGRATIONS);
