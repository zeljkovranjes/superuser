// Makes cloudflare/ complete on its own, for the Deploy to Cloudflare button, which copies one folder: the Worker as one file
// and the migrations. `npm run bundle` writes them, `npm run check` fails when they are out of date.

import { existsSync, mkdirSync, readdirSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { build } from "esbuild";

const HERE = new URL("./", import.meta.url);
const OUT = new URL("cloudflare/", HERE);

const { outputFiles } = await build({
  absWorkingDir: decodeURIComponent(HERE.pathname),
  entryPoints: ["worker/index.ts"],
  bundle: true,
  format: "esm",
  target: "es2024",
  write: false,
  legalComments: "none",
  banner: { js: "// Made by `npm run bundle` in services/network from worker/, src/ and adapters/. Don't edit it here." },
});
const files = new Map([["worker.js", outputFiles[0].text]]);
for (const name of readdirSync(new URL("migrations/", HERE)).sort()) files.set(`migrations/${name}`, readFileSync(new URL(`migrations/${name}`, HERE), "utf8"));

const kept = existsSync(new URL("migrations/", OUT)) ? readdirSync(new URL("migrations/", OUT)).map((name) => `migrations/${name}`) : [];
const gone = kept.filter((name) => !files.has(name));
const read = (name: string) => (existsSync(new URL(name, OUT)) ? readFileSync(new URL(name, OUT), "utf8") : null);
const old = [...files].filter(([name, text]) => read(name) !== text).map(([name]) => name);

if (process.argv.includes("--check")) {
  for (const name of [...old, ...gone]) console.error(`cloudflare/${name} is out of date.`);
  if (old.length + gone.length > 0) {
    console.error("Run npm run bundle and commit the result.");
    process.exit(1);
  }
  console.log("The bundle for the deploy button is up to date.");
} else {
  mkdirSync(new URL("migrations/", OUT), { recursive: true });
  for (const name of gone) rmSync(new URL(name, OUT));
  for (const [name, text] of files) writeFileSync(new URL(name, OUT), text);
  console.log(`Wrote ${files.size} files to cloudflare/.`);
}
