import assert from "node:assert/strict";
import { it } from "node:test";
import { problems } from "./boundary.ts";

it("the boundary check catches SQL and drivers in API code", () => {
  assert.equal(problems("a.ts", 'import { x } from "./b.ts";\n// SELECT a FROM b is only a comment').length, 0);
  assert.equal(problems("a.ts", 'import { DatabaseSync } from "node:sqlite";').length, 2);
  assert.equal(problems("a.ts", 'const q = "SELECT seq FROM punishments";').length, 1);
  assert.equal(problems("a.ts", "await db.prepare(text).run();").length, 1);
});
