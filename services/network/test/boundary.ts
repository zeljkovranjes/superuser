// Fails when API code reaches for a database itself: an import that leaves src/ for anything but the shared picture,
// signature and text helpers, or a string that is SQL.

import { readdirSync, readFileSync } from "node:fs";
import ts from "typescript";

const SRC = new URL("../src/", import.meta.url);
const HELPERS = /^\.\.\/\.\.\/storage\/cloudflare-d1\/src\/(png|sign|text)\.ts$/;
const SQL = /\b(SELECT\s[^;`]{1,400}\sFROM\s|INSERT\s+(OR\s+\w+\s+)?INTO|UPDATE\s+\w+\s+SET|DELETE\s+FROM|CREATE\s+(TABLE|INDEX)|PRAGMA|BEGIN\s+(IMMEDIATE|TRANSACTION)|json_each)\b/s;
const DRIVER = /\b(D1Database|D1PreparedStatement|DatabaseSync|sqlite|postgres|mysql|\.prepare\s*\(|\.batch\s*\()/i;

/** What is wrong with one file of the API. */
export function problems(file: string, code: string): string[] {
  const found: string[] = [];
  const text = code.replace(/\/\*[\s\S]*?\*\/|^\s*\/\/.*$/gm, "");
  for (const { fileName: from } of ts.preProcessFile(code, true, true).importedFiles) if (!/^\.\/[\w-]+\.ts$/.test(from) && !HELPERS.test(from)) found.push(`${file}: imports ${from}`);
  if (SQL.test(text)) found.push(`${file}: contains SQL: ${SQL.exec(text)![0].slice(0, 60)}`);
  if (DRIVER.test(text)) found.push(`${file}: names a database driver: ${DRIVER.exec(text)![0]}`);
  return found;
}

if (import.meta.main) {
  const files = readdirSync(SRC).filter((file) => file.endsWith(".ts"));
  const found = files.flatMap((file) => problems(file, readFileSync(new URL(file, SRC), "utf8")));
  for (const problem of found) console.error(problem);
  console.log(found.length ? "The API must reach the database only through src/adapter.ts." : `No SQL and no driver in the ${files.length} files of the API.`);
  process.exit(found.length ? 1 : 0);
}
