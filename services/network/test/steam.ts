// A stand-in for Steam's sign-in page on this machine, so that whole sign-ins can run without a Steam account. Only test
// hosts use it: the real backends have no setting for another Steam. node test/steam.ts <port>

import { randomBytes } from "node:crypto";
import { createServer } from "node:http";

const port = Number(process.argv[2] || 8390);
const issued = new Map<string, string>();

createServer(async (request, response) => {
  const url = new URL(request.url!, `http://localhost:${port}`);
  if (request.method === "POST") {
    let body = "";
    for await (const part of request) body += part;
    const answer = new URLSearchParams(body);
    const known = issued.get(answer.get("openid.sig") ?? "");
    issued.delete(answer.get("openid.sig") ?? "");
    const valid = known === answer.get("openid.response_nonce") && answer.get("openid.mode") === "check_authentication";
    response.end(`ns:http://specs.openid.net/auth/2.0\nis_valid:${valid}\n`);
    return;
  }
  // Who signs in comes from the header the test browser sends
  const steam = String(request.headers["x-test-steam"] ?? "");
  const back = new URL(url.searchParams.get("openid.return_to")!);
  const identity = `https://steamcommunity.com/openid/id/${steam}`;
  const sig = randomBytes(20).toString("base64url");
  const nonce = `${new Date().toISOString().slice(0, 19)}Z${randomBytes(6).toString("hex")}`;
  issued.set(sig, nonce);
  const fields = { ns: "http://specs.openid.net/auth/2.0", mode: "id_res", op_endpoint: `http://localhost:${port}/openid/login`, claimed_id: identity, identity, return_to: back.href, response_nonce: nonce, assoc_handle: "1", signed: "signed,op_endpoint,claimed_id,identity,return_to,response_nonce,assoc_handle", sig };
  for (const [key, value] of Object.entries(fields)) back.searchParams.set(`openid.${key}`, value);
  response.writeHead(302, { location: back.href }).end();
}).listen(port, "127.0.0.1", () => console.log(`Test Steam on ${port}`));
