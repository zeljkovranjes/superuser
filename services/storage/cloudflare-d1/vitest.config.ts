import { fileURLToPath } from "node:url";
import { cloudflareTest, readD1Migrations } from "@cloudflare/vitest-plugin";
import { defineConfig } from "vitest/config";

// Modules the Workers runtime and the plugin provide ("cloudflare:test" itself is the plugin's own).
const RUNTIME_MODULES = /^cloudflare:(?!test$)[\w-]+$/;

export default defineConfig(async () => {
  const migrations = await readD1Migrations(fileURLToPath(new URL("./migrations", import.meta.url)));
  return {
    plugins: [
      cloudflareTest({
        wrangler: { configPath: "./wrangler.jsonc" },
        miniflare: {
          bindings: { ACCESS_KEY: "superuser-test-access-key-000000000001", TEST_MIGRATIONS: migrations },
        },
      }),
      {
        // wrangler depends on the npm package "cloudflare", and Vite then resolves "cloudflare:workers",
        // "cloudflare:snapshot" and the like to that package instead of leaving them to the Workers runtime.
        name: "workers-runtime-modules",
        enforce: "pre",
        resolveId(id: string) {
          if (RUNTIME_MODULES.test(id)) return { id, external: true };
        },
        configEnvironment(_name: string, config: { resolve?: { builtins?: (string | RegExp)[] } }) {
          config.resolve ??= {};
          config.resolve.builtins = [...(config.resolve.builtins ?? []), RUNTIME_MODULES];
        },
      },
    ],
    test: { setupFiles: ["./test/apply-migrations.ts"] },
  };
});
