// Signing in with Steam (OpenID 2.0) and the confirmation page. The backend asks Steam itself whether a sign-in is real;
// a Steam ID that a game server sends proves nothing.

import type { SignIn } from "./adapter.ts";
import { Refusal, SIGN_IN_EXPIRED, STEAM_DOWN } from "./answers.ts";
import type { Api } from "./api.ts";
import { page } from "./page.ts";
import { HEX32, HEX64, hmacHex, isSteamId, randomId, verify } from "./token.ts";

const NAMESPACE = "http://specs.openid.net/auth/2.0";
const LOGIN_MS = 12 * 60 * 60_000;
const INVALID = "Steam didn't confirm this sign-in. Use the same Steam account as in the game and start again in Superuser.";

export interface Steam {
  /** Where people sign in. */
  endpoint: string;
  /** Asks Steam whether it issued this answer. Throws when Steam can't be asked. */
  check(answer: URLSearchParams): Promise<boolean>;
}

export const STEAM: Steam = {
  endpoint: "https://steamcommunity.com/openid/login",
  async check(answer) {
    const response = await fetch(this.endpoint, {
      method: "POST",
      redirect: "manual",
      signal: AbortSignal.timeout(8000),
      headers: { "content-type": "application/x-www-form-urlencoded" },
      body: answer.toString(),
    });
    if (response.status !== 200) throw new Error(`Steam answered ${response.status}`);
    const lines = (await response.text()).slice(0, 1024).split(/\r?\n/);
    return lines.filter((line) => line.startsWith("is_valid:")).join() === "is_valid:true" && lines.every((line) => line === "" || line === "is_valid:true" || line === `ns:${NAMESPACE}`);
  },
};

/** Six digits to compare by eye. They prove nothing. */
export async function displayCode(api: Api, device: string): Promise<string> {
  const mac = await hmacHex(api.secrets.tokenSecret, `superuser/network/code/v1\n${device}`);
  return (Number.parseInt(mac.slice(0, 12), 16) % 1_000_000).toString().padStart(6, "0");
}

export class Pages {
  #api: Api;
  #steam: Steam;

  constructor(api: Api, steam: Steam) {
    this.#api = api;
    this.#steam = steam;
  }

  async handle(request: Request, base: string, path: string, search: string): Promise<Response> {
    try {
      const url = new URL(base + path + search);
      const get = request.method === "GET";
      if (!get && request.method !== "POST") throw new Refusal("bad", "Unsupported request.");
      if (path === "/steam/link" && get) return await this.#consent(url, base);
      if (path === "/steam/confirm" && !get) return await this.#start(request, url, base);
      if (path === "/steam/return" && get) return await this.#return(request, url, base);
      if (path === "/confirm") return await (get ? this.#ask(request, url, base) : this.#confirm(request, url, base));
      throw new Refusal("missing", "There is no such page.");
    } catch (error) {
      if (!(error instanceof Refusal)) console.error(`page ${path} failed: ${error instanceof Error ? error.message : String(error)}`);
      const known = error instanceof Refusal ? error : new Refusal("busy", "The backend couldn't do this now. Try again.");
      return page({ state: "failed", message: known.message }, known.code === "busy" ? 503 : known.code === "missing" ? 404 : 403);
    }
  }

  // A __Host- cookie can't be set by another host or read by a script. It needs https, which a server on localhost lacks
  #cookie(base: string, name: string, value: string, seconds: number): string {
    const secure = base.startsWith("https:");
    return `${secure ? "__Host-" : ""}${name}=${value}; Path=/; Max-Age=${seconds}; HttpOnly; SameSite=Lax${secure ? "; Secure" : ""}`;
  }

  #read(request: Request, base: string, name: string): string {
    const full = (base.startsWith("https:") ? "__Host-" : "") + name;
    const cookies = (request.headers.get("cookie") ?? "").slice(0, 8192).split(/;\s*/);
    const found = cookies.filter((cookie) => cookie.startsWith(`${full}=`));
    return found.length === 1 ? found[0].slice(full.length + 1) : "";
  }

  async #login(request: Request, base: string): Promise<string> {
    const match = /^(7656119\d{10})\.(\d{13})\.([0-9a-f]{64})$/.exec(this.#read(request, base, "SuperuserLogin"));
    if (!match || Number(match[2]) <= this.#api.now()) return "";
    return (await verify(this.#api.secrets.tokenSecret, `superuser/network/login/v1\n${match[1]}\n${match[2]}`, match[3])) ? match[1] : "";
  }

  async #loginCookie(base: string, steam: string): Promise<string> {
    const until = this.#api.now() + LOGIN_MS;
    const mac = await hmacHex(this.#api.secrets.tokenSecret, `superuser/network/login/v1\n${steam}\n${until}`);
    return this.#cookie(base, "SuperuserLogin", `${steam}.${until}.${mac}`, LOGIN_MS / 1000);
  }

  /** The form's token belongs to this browser and this one thing. */
  async #formToken(flow: string, about: string): Promise<string> {
    return hmacHex(this.#api.secrets.tokenSecret, `superuser/network/form/v1\n${flow}\n${about}`);
  }

  async #checkForm(request: Request, base: string, about: string): Promise<void> {
    const flow = this.#read(request, base, "SuperuserFlow");
    const type = request.headers.get("content-type") ?? "";
    const body = /^application\/x-www-form-urlencoded(?:;|$)/i.test(type) ? (await request.text()).slice(0, 200) : "";
    const sent = /^csrf=([0-9a-f]{64})$/.exec(body)?.[1];
    if (request.headers.get("origin") !== new URL(base).origin || !HEX32.test(flow) || !sent || !(await verify(this.#api.secrets.tokenSecret, `superuser/network/form/v1\n${flow}\n${about}`, sent)))
      throw new Refusal("denied", "This page is out of date. Open it again from the game.");
  }

  async #open(device: string | null): Promise<SignIn> {
    const signIn = device && HEX32.test(device) ? await this.#api.store.signIn(device, this.#api.now()) : null;
    if (!signIn || signIn.response_nonce !== "") throw new Refusal("denied", SIGN_IN_EXPIRED);
    return signIn;
  }

  async #consent(url: URL, base: string): Promise<Response> {
    const signIn = await this.#open(url.searchParams.get("device"));
    const flow = randomId();
    const detail = JSON.parse(signIn.detail) as { name: string; origin_name: string; target_name: string };
    const pair = signIn.purpose === "pair";
    if (signIn.purpose === "login") throw new Refusal("denied", SIGN_IN_EXPIRED);
    return page(
      {
        state: "consent",
        title: pair ? "Link a server to your network" : "Open a remote session",
        code: await displayCode(this.#api, signIn.device),
        steamId: signIn.steam_id,
        lines: pair
          ? [["Server", detail.name]]
          : [
              ["You play on", detail.origin_name],
              ["You will manage", detail.target_name],
              ["Lasts at most", "30 minutes"],
            ],
        warning: pair
          ? "The server can then ban and gag players on your whole network. Only continue if you started this in the game."
          : "The server you play on can then kick and message players there for you. Only continue if you started this in the game and trust that server.",
        action: `${base}/steam/confirm?device=${signIn.device}`,
        csrf: await this.#formToken(flow, `sign-in ${signIn.device}`),
        button: "Continue with Steam",
        steam: true,
      },
      200,
      [this.#cookie(base, "SuperuserFlow", flow, 600)],
    );
  }

  async #start(request: Request, url: URL, base: string): Promise<Response> {
    const signIn = await this.#open(url.searchParams.get("device"));
    await this.#checkForm(request, base, `sign-in ${signIn.device}`);
    // Signed in here before: a session needs no second trip to Steam. Linking a server always asks Steam
    if (signIn.purpose === "remote" && (await this.#login(request, base)) === signIn.steam_id) {
      if (!(await this.#api.store.claimSignIn(signIn.device, `login ${signIn.device}`, this.#api.now()))) throw new Refusal("denied", SIGN_IN_EXPIRED);
      return this.#finish(signIn, base, []);
    }
    return this.#toSteam(base, signIn.device, this.#read(request, base, "SuperuserFlow"));
  }

  async #toSteam(base: string, device: string, flow: string, cookies: string[] = []): Promise<Response> {
    const select = `${NAMESPACE}/identifier_select`;
    const query = new URLSearchParams({
      "openid.ns": NAMESPACE,
      "openid.mode": "checkid_setup",
      "openid.realm": `${base}/`,
      "openid.return_to": await this.#returnTo(base, device, flow),
      "openid.claimed_id": select,
      "openid.identity": select,
    });
    const response = new Response(null, { status: 303, headers: { location: `${this.#steam.endpoint}?${query}`, "cache-control": "no-store", "referrer-policy": "no-referrer" } });
    for (const cookie of cookies) response.headers.append("set-cookie", cookie);
    return response;
  }

  async #returnTo(base: string, device: string, flow: string): Promise<string> {
    return `${base}/steam/return?device=${device}&state=${await this.#formToken(flow, `return ${device}`)}`;
  }

  async #return(request: Request, url: URL, base: string): Promise<Response> {
    const { device, steam, nonce, data } = await this.#assertion(request, url, base);
    const now = this.#api.now();
    const signIn = await this.#open(device);
    if (signIn.steam_id !== steam) throw new Refusal("denied", INVALID);
    // Taken before Steam is asked, so two answers at once can't both count. Only Steam's yes gives any right
    if (!(await this.#api.store.claimSignIn(device, nonce, now))) throw new Refusal("denied", SIGN_IN_EXPIRED);
    let valid: boolean;
    try {
      valid = await this.#steam.check(data);
    } catch {
      await this.#api.store.dropSignIn(device);
      throw new Refusal("busy", STEAM_DOWN);
    }
    if (!valid) {
      await this.#api.store.dropSignIn(device);
      throw new Refusal("denied", INVALID);
    }
    return this.#finish(signIn, base, [await this.#loginCookie(base, steam)]);
  }

  /** Steam's answer, checked for everything that can be checked without Steam. */
  async #assertion(request: Request, url: URL, base: string): Promise<{ device: string; steam: string; nonce: string; data: URLSearchParams }> {
    const invalid = () => new Refusal("denied", INVALID);
    const params = url.searchParams;
    const device = params.get("device") ?? "";
    const state = params.get("state") ?? "";
    const flow = this.#read(request, base, "SuperuserFlow");
    if (url.search.length > 4096 || !HEX32.test(device) || !HEX64.test(state) || !HEX32.test(flow)) throw invalid();
    const returnTo = await this.#returnTo(base, device, flow);
    if (returnTo !== `${base}/steam/return?device=${device}&state=${state}`) throw invalid();
    const required = ["op_endpoint", "identity", "claimed_id", "return_to", "response_nonce", "assoc_handle"];
    const fields = [...required, "ns", "mode", "signed", "sig"];
    const data = new URLSearchParams();
    for (const field of fields) {
      const value = params.get(`openid.${field}`);
      if (!value || !/^[\x21-\x7e]{1,512}$/.test(value)) throw invalid();
      data.set(`openid.${field}`, value);
    }
    const signed = data.get("openid.signed")!.split(",");
    const identity = data.get("openid.identity")!;
    const steam = /^https:\/\/steamcommunity\.com\/openid\/id\/(\d{17})$/.exec(identity)?.[1] ?? "";
    const nonce = data.get("openid.response_nonce")!;
    const age = this.#api.now() - Date.parse(nonce.slice(0, 20));
    if (
      // Exactly these fields: no duplicates, no extensions, nothing unsigned
      params.size !== fields.length + 2 ||
      data.get("openid.ns") !== NAMESPACE ||
      data.get("openid.mode") !== "id_res" ||
      data.get("openid.op_endpoint") !== this.#steam.endpoint ||
      data.get("openid.claimed_id") !== identity ||
      data.get("openid.return_to") !== returnTo ||
      !isSteamId(steam) ||
      required.some((name) => !signed.includes(name)) ||
      !Number.isFinite(age) ||
      age > 5 * 60_000 ||
      age < -60_000
    )
      throw invalid();
    data.set("openid.mode", "check_authentication");
    return { device, steam, nonce, data };
  }

  async #finish(signIn: SignIn, base: string, cookies: string[]): Promise<Response> {
    if (signIn.purpose === "login") {
      const { command } = JSON.parse(signIn.detail) as { command: string };
      await this.#api.store.dropSignIn(signIn.device);
      const response = new Response(null, { status: 303, headers: { location: `${base}/confirm?c=${command}`, "cache-control": "no-store" } });
      for (const cookie of cookies) response.headers.append("set-cookie", cookie);
      return response;
    }
    const pair = signIn.purpose === "pair";
    const done = pair ? await this.#api.finishPairing(signIn.device, signIn.detail, signIn.steam_id) : await this.#api.finishSession(signIn.device, signIn.detail, signIn.steam_id);
    if (!done) throw new Refusal("denied", SIGN_IN_EXPIRED);
    return page({ state: "done", title: pair ? "The server is linked" : "The remote session is open", message: "Go back to the game. You can close this page." }, 200, cookies);
  }

  // ---- Confirming one command

  async #shown(url: URL) {
    const id = url.searchParams.get("c") ?? "";
    const shown = await this.#api.confirmation(id);
    if (!shown) throw new Refusal("missing", "There is nothing to confirm. The command ran out, was cancelled or was confirmed already.");
    return { id, ...shown };
  }

  async #ask(request: Request, url: URL, base: string): Promise<Response> {
    const { id, command, what, details, target, origin, local } = await this.#shown(url);
    const flow = randomId();
    const cookie = this.#cookie(base, "SuperuserFlow", flow, 600);
    if ((await this.#login(request, base)) !== command.actor_steam_id) {
      // Signing in changes nothing yet: it leads back to this page
      const device = randomId();
      const now = this.#api.now();
      await this.#api.store.addSignIn({ device, purpose: "login", steam_id: command.actor_steam_id, detail: JSON.stringify({ command: id }), response_nonce: "", expires_at: command.expires_at }, now);
      return this.#toSteam(base, device, flow, [cookie]);
    }
    const left = Math.max(1, Math.ceil((command.expires_at - this.#api.now()) / 1000));
    return page(
      {
        state: "confirm",
        what,
        lines: [
          ...details,
          ["On", local && command.action !== "change_staff" ? `This server: ${target}` : target],
          ["Asked from", origin],
          ["By", `${command.actor_name} (${command.actor_steam_id})`],
          ["Time left", left >= 60 ? `${Math.floor(left / 60)} min ${left % 60} s` : `${left} s`],
        ],
        action: `${base}/confirm?c=${id}`,
        csrf: await this.#formToken(flow, `confirm ${id} ${command.actor_steam_id}`),
        danger: command.action === "restart_server",
      },
      200,
      [cookie],
    );
  }

  async #confirm(request: Request, url: URL, base: string): Promise<Response> {
    const { id, what } = await this.#shown(url);
    const steam = await this.#login(request, base);
    if (steam === "") throw new Refusal("denied", "You are signed out. Open the page again from the game.");
    await this.#checkForm(request, base, `confirm ${id} ${steam}`);
    if (!(await this.#api.confirm(id, steam))) throw new Refusal("denied", "This can't be confirmed any more: the session ended, or your rank no longer allows it.");
    return page({ state: "done", title: "Confirmed", message: `${what} Go back to the game to see the result.` }, 200);
  }
}
