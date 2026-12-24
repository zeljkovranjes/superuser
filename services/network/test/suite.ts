// What every backend must do, over both routes and any adapter. test/adapters.test.ts runs it for the built-in three.

import assert from "node:assert/strict";
import { randomUUID } from "node:crypto";
import { describe, it } from "node:test";
import type { Store } from "../src/adapter.ts";
import { nextPollMs } from "../src/poll.ts";
import { ABILITIES, ban, BASE, Browser, GameServer, hmac, type Json, Linked, OWNER, Refused, revoke, SECRETS, sha256, staff, steamId, Tool, World } from "./client.ts";

const refused = (code: string, saying = /./) => (error: unknown) => error instanceof Refused && error.code === code && saying.test(error.message);

export function suite(name: string, open: () => Promise<Store>): void {
  const world = async () => new World(await open());
  /** Two linked servers, the first over the route under test and the main one. */
  const pair = async (Route: new (w: World) => Linked) => {
    const w = await world();
    const a = await new Route(w).link("Alpha");
    const b = await new GameServer(w).link("Beta");
    await b.sync({ profile: { name: "Beta", address: "", gamemode: "Sandbox", abilities: ABILITIES } });
    return { w, a, b };
  };

  for (const Route of [GameServer, Tool]) {
    describe(`${name}, ${Route === Tool ? "JSON route" : "game route"}`, () => {
      it("links a server only with the pairing secret and the owner's own Steam sign-in", async () => {
        const w = await world();
        const a = new Route(w);
        await assert.rejects(a.startPair("Alpha", OWNER, "not the pairing secret"), refused("auth"));
        await assert.rejects(a.startPair("Alpha", steamId()), refused("denied"));

        const start = await a.startPair("Alpha");
        a.id = start.server_id;
        a.token = start.token;
        assert.equal(await a.paired(start.device), false);
        await assert.rejects(a.sync(), refused("auth"), "the token must do nothing before the sign-in");

        const stranger = new Browser(w, steamId());
        assert.ok((await stranger.open(start.url)).includes(start.code), "both screens show the code");
        assert.match(await stranger.press(), /didn&#39;t confirm/);
        const forger = new Browser(w, OWNER);
        await forger.open(start.url);
        assert.match(await forger.press(BASE, true), /didn&#39;t confirm/, "an answer Steam didn't issue");
        assert.equal((await w.store.servers()).length, 0);

        await a.link("Alpha");
        const [server] = await w.store.servers();
        assert.equal(server.token_hash, sha256(a.token), "only the hash is stored");
        assert.ok(!JSON.stringify(server).includes(a.token.split(".")[1]));
        assert.equal((await a.load()).config.main_server_id, a.id, "the first server is the main one");
        await a.sync();
      });

      it("refuses the sign-in when Steam can't be asked, and lets nobody in without it", async () => {
        const w = await world();
        const a = new Route(w);
        const start = await a.startPair("Alpha");
        const browser = new Browser(w, OWNER);
        await browser.open(start.url);
        w.steamDown = true;
        assert.match(await browser.press(), /Steam didn&#39;t answer/);
        assert.equal((await w.store.servers()).length, 0);
        w.now += 5 * 60_000 + 1;
        await assert.rejects(new Route(w).paired.call(Object.assign(a, { id: start.server_id, token: start.token }), start.device), refused("auth"));
      });

      it("brings a ban, its lift and a player's history to the other server", async () => {
        const { w, a, b } = await pair(Route);
        const cursor = (await b.sync()).cursor;
        const change = ban(w, { reason: 'Cheating "aimbot" ✓' });
        await a.change(change);
        const got = await b.sync({ since: cursor });
        assert.equal(got.punishments.length, 1);
        assert.partialDeepStrictEqual(got.punishments[0], { id: change.id, target_steam_id: change.steam, target_name: "Zoë ✓", reason: change.reason, origin_server_id: a.id, target_server_id: null, revoked: false });
        assert.equal(got.audit[0].origin_server_id, a.id);

        await a.change(change);
        assert.deepEqual((await b.sync({ since: got.cursor })).punishments ?? [], [], "the same change again changes nothing");

        await assert.rejects(b.change(revoke(change.id)), refused("denied"), "another server can't undo it for everyone");
        await a.change(revoke(change.id));
        const lifted = await b.sync({ since: got.cursor });
        assert.partialDeepStrictEqual(lifted.punishments[0], { id: change.id, revoked: true, revoke_reason: "Appealed" });
        assert.equal((await a.history(change.steam)).punishments.length, 1);
      });

      it("lets only ranks with network.ban_global punish everywhere", async () => {
        const { w, a, b } = await pair(Route);
        const mod = steamId();
        await a.change(staff(mod, "moderator"));
        const here = { actor: mod, actor_name: "Mod", rank: "moderator" };
        await assert.rejects(a.change(ban(w, here)), refused("denied"));
        await a.change(ban(w, { ...here, everywhere: false }));
        const main = a instanceof GameServer ? a : Object.assign(new GameServer(w), { id: a.id, token: a.token });
        await main.change({ op: "ranks", id: randomUUID(), permissions: { moderator: ["network.ban_global", "admin.everything"] }, actor: OWNER, actor_name: "" });
        await a.change(ban(w, here));
        assert.deepEqual((await a.load()).config.rank_permissions, { moderator: ["network.ban_global"] });
        await assert.rejects(b.change(staff(mod, "admin")), refused("denied", /main server/));
        await assert.rejects(a.change(ban(w, { steam: OWNER })), refused("denied"), "the network owner is never punished");
      });

      it("assigns, scopes and removes staff everywhere", async () => {
        const { a, b } = await pair(Route);
        const mod = steamId();
        await a.change(staff(mod, "moderator", { scope: "scoped", servers: [b.id] }));
        const first = await b.sync();
        assert.partialDeepStrictEqual(first.staff[0], { steam_id: mod, rank_id: "moderator", scope: "scoped", servers: [b.id] });
        await a.change(staff(mod, "", { scope: "global" }));
        const second = await b.sync({ since: first.cursor });
        assert.partialDeepStrictEqual(second.staff[0], { steam_id: mod, rank_id: "", servers: [] });
        assert.deepEqual((await b.load()).staff, []);
      });

      it("removes a server at once and undoes its recent punishments, whatever times it wrote on them", async () => {
        const { w, a, b } = await pair(Route);
        const bad = await new GameServer(w).link("Gamma");
        const old = ban(w);
        await bad.change(old);
        w.now += 2 * 3_600_000;
        const recent = [ban(w), ban(w, { type: "gag" }), ban(w, { type: "warn", points: 2, created: w.now - 30 * 86_400_000 })];
        for (const change of recent) await bad.change(change);
        const kept = ban(w);
        await b.change(kept);
        const { cursor } = await b.sync();

        const { url } = await a.ask("revoke_server", { server: bad.id, window: "1h" });
        const owner = new Browser(w, OWNER);
        assert.match(await owner.open(url), /Remove Gamma from the network and undo every punishment it made in the last hour.*Punishments it undoes<\/dt><dd>3, on every server/s);
        assert.equal((await bad.sync()).ok, true);
        assert.match(await owner.press(), /Confirmed/);
        assert.match((await w.store.command(new URL(url).searchParams.get("c")!))!.result_message, /3 punishments of it were undone/);
        await assert.rejects(bad.sync(), refused("revoked"));
        await assert.rejects(bad.change(ban(w)), refused("revoked"));

        const got = await b.sync({ since: cursor });
        assert.deepEqual(got.punishments.map((p: Json) => p.id).sort(), recent.map((c) => c.id).sort());
        assert.ok(got.punishments.every((p: Json) => p.revoked && p.revoked_by === OWNER));
        assert.partialDeepStrictEqual(got.servers[0], { server_id: bad.id, status: "revoked" });
        assert.equal((await a.history(old.steam)).punishments[0].revoked, false);
        assert.equal((await a.history(kept.steam)).punishments[0].revoked, false);
        await assert.rejects(a.ask("revoke_server", { server: bad.id, window: "all" }), refused("missing"));
      });

      it("does what only the network owner may once, after that Steam account confirmed it", async () => {
        const { w, a, b } = await pair(Route);
        const change = ban(w);
        await b.change(change);
        const punishment = async () => (await b.history(change.steam)).punishments[0];
        const config = async () => (await b.load()).config;
        const { cursor } = await b.sync();

        const gamma = await new GameServer(w).link("Gamma");
        const session = await b.session(gamma);
        const owners: [string, Json, RegExp, () => Promise<unknown>, unknown][] = [
          ["end_session", { session }, /End the remote session of Staff.*Beta \(.*Gamma \(/s, async () => (await w.store.session(session))!.ended, "The network owner ended it."],
          ["revoke_punishment", { punishment: change.id, reason: "Mistake" }, /Undo the ban of Zoë ✓.*Prop spam.*Beta/s, async () => (await punishment()).revoked, true],
          ["change_config", { host_mode: "cf_paid", base_poll_ms: 4000 }, /Cloudflare Free {2}→ {2}Cloudflare Paid.*15 seconds {2}→ {2}4 seconds/s, async () => (await config()).base_poll_ms, 4000],
          ["change_config", { main_server_id: b.id }, /<h1>Make Beta the main server.*Alpha \(.*→ {2}Beta \(/s, async () => (await config()).main_server_id, b.id],
          ["revoke_server", { server: gamma.id, window: "none" }, /Remove Gamma from the network\..*they all stay/s, async () => (await w.store.server(gamma.id))!.status, "revoked"],
        ];
        for (const [action, payload, says, now, then] of owners) {
          const before = await now();
          const late = await a.ask(action, payload);
          w.now += 2 * 60_000 + 1;
          assert.match(await new Browser(w, OWNER).open(late.url), /nothing to confirm/, "an expired page");

          await assert.rejects(a.ask(action, payload, steamId()), refused("denied", /Only the network owner/));
          const { url, command } = await a.ask(action, payload);
          const stranger = new Browser(w, steamId());
          assert.match(await stranger.open(url), /didn&#39;t confirm/);
          stranger.html = `<form action="${url}"><input name="csrf" value="${"0".repeat(64)}">`;
          assert.doesNotMatch(await stranger.press(), /Confirmed/);
          const [owner, second] = [new Browser(w, OWNER), new Browser(w, OWNER)];
          assert.match(await owner.open(url), says);
          await second.open(url);
          assert.deepEqual(await now(), before, "nothing before Confirm");
          const pressed = [await owner.press(), await second.press()];
          assert.match(pressed[0], /Confirmed/);
          assert.match(pressed[1], /nothing to confirm/, "a used page");
          assert.deepEqual(await now(), then);
          assert.equal((await w.store.command(command.id))!.status, "succeeded");
          assert.deepEqual((await a.sync({ inbox: -1 })).inbox?.run ?? [], [], "the backend did it, not the server");
        }
        assert.partialDeepStrictEqual(await punishment(), { revoke_reason: "Mistake", revoked_by: OWNER });
        const { next_poll_ms, config: news } = await b.sync({ since: cursor });
        assert.equal(next_poll_ms, 4000);
        assert.partialDeepStrictEqual(news, { host_mode: "cf_paid", daily_budget: 300_000 });
        await assert.rejects(a.ask("change_config", { base_poll_ms: 1 }), refused("bad"));
      });

      it("gives nothing but the start of a link to someone who has the pairing secret and a linked server's key", async () => {
        const { w, a, b } = await pair(Route);
        const change = ban(w);
        await b.change(change);
        const session = await b.session(a);
        const state = async () => JSON.stringify([(await a.load()).servers, (await a.load()).config, await w.store.punishments([change.id]), await w.store.sessions(w.now)]);
        const before = await state();

        // Everything they can send for the owner, with the secret wherever it used to count
        const tool = Object.assign(new Tool(w), { id: a.id, token: a.token });
        const proof = { pairing_secret: SECRETS.pairingSecret, steam_id: OWNER };
        for (const [method, path, body] of [
          ["POST", `/servers/${b.id}/revoke`, { window: "all" }],
          ["POST", `/punishments/${change.id}/revoke`, { reason: "x" }],
          ["PATCH", "/config", { main_server_id: b.id }],
          ["POST", "/remote-commands", { action: "end_session", payload: { session } }],
        ] as const) {
          const { command, confirm } = await tool.call(method, path, { ...proof, ...body, id: randomUUID() });
          assert.deepEqual([confirm, command.status], [true, "waiting"]);
          await tool.ack(command.id, "succeeded");
          assert.equal((await w.store.command(command.id))!.status, "waiting");
        }
        const owner = await w.fetch(new Request(`${BASE}/v1/owner?w=${a.id}`));
        assert.equal(owner.status, 404);
        await assert.rejects(new Tool(w).call("DELETE", `/remote-sessions/${session}`, proof, SECRETS.pairingSecret), refused("auth"));
        assert.equal(await state(), before);

        // What the backend once made from the pairing secret signs nothing
        const waiting = (await w.store.openCommands())[0].id;
        for (const key of [SECRETS.pairingSecret, `superuser/network/token-secret/v1\n${SECRETS.pairingSecret}`]) {
          const until = w.now + 3_600_000;
          const flow = "a".repeat(32);
          const cookie = `__Host-SuperuserLogin=${OWNER}.${until}.${hmac(key, `superuser/network/login/v1\n${OWNER}\n${until}`)}; __Host-SuperuserFlow=${flow}`;
          const page = `${BASE}/confirm?c=${waiting}`;
          assert.equal((await w.fetch(new Request(page, { headers: { cookie } }))).status, 303, "sent to Steam like anybody else");
          const press = (csrf: string, cookies: string) => w.fetch(new Request(page, { method: "POST", body: `csrf=${csrf}`, headers: { cookie: cookies, origin: BASE, "content-type": "application/x-www-form-urlencoded" } }));
          const form = hmac(key, `superuser/network/form/v1\n${flow}\nconfirm ${waiting} ${OWNER}`);
          assert.equal((await press(form, cookie)).status, 403);
          const real = `__Host-SuperuserLogin=${OWNER}.${until}.${hmac(await w.store.signingKey("x"), `superuser/network/login/v1\n${OWNER}\n${until}`)}; __Host-SuperuserFlow=${flow}`;
          assert.equal((await press(form, real)).status, 403, "a forged form, even signed in");
          const salt = (await w.store.glance(b.id, "")).server!.token_salt;
          const forged = Object.assign(new Route(w), { id: b.id, token: `${b.id}.${hmac(key, `superuser/network/server/v1\n${b.id}\n${salt}`)}` });
          await assert.rejects(forged.sync(), refused("auth"));
        }
        assert.equal(await state(), before);
      });

      it("keeps the servers linked when the pairing secret changes, and asks for the new one", async () => {
        const { w, a, b } = await pair(Route);
        const later = new World(w.store, "cf_free", { ...SECRETS, pairingSecret: "another-pairing-secret" });
        for (const server of [a, b]) assert.equal((await Object.assign(new Route(later), { id: server.id, token: server.token }).sync()).ok, true);
        await assert.rejects(new Route(later).startPair("Gamma"), refused("auth"));
        assert.ok((await new Route(later).startPair("Gamma", OWNER, "another-pairing-secret")).url);
      });

      it("runs a remote command only for the person who signed in, on the one server they signed in for", async () => {
        const { w, a, b } = await pair(Route);
        const c = await new GameServer(w).link("Gamma");
        await c.sync({ profile: { name: "Gamma", address: "", gamemode: "Yard", abilities: [["change_map", "This game can't change maps from Superuser."], ["kick_player", ""]] } });
        const kick = (more: Json = {}) => ({ id: randomUUID(), action: "kick_player", payload: { steam: steamId(), reason: "Spam" }, ...more });
        await assert.rejects(a.queue(kick({ steam: OWNER, name: "Owner" })), refused("denied", /Sign in/), "claiming to be the owner isn't enough");
        await assert.rejects(a.openSession(b.id, steamId()), refused("denied"));

        const session = await a.session(b);
        await assert.rejects(b.queue(kick({ session })), refused("denied"), "a session belongs to the server it was opened on");
        await assert.rejects(a.queue(kick({ session, target: c.id })), refused("denied", /another server/));

        const command = kick({ session });
        const queued = await a.queue(command);
        assert.partialDeepStrictEqual(queued.command, { target: b.id, actor: OWNER, status: "queued" });
        await a.queue(command);
        const [run, ...rest] = (await b.sync()).inbox.run;
        assert.equal(rest.length, 0);
        assert.partialDeepStrictEqual(run, { id: command.id, action: "kick_player", payload: command.payload, actor: OWNER });
        assert.equal((await b.sync()).inbox.run[0].id, command.id, "offered again until it is answered");
        await b.ack(command.id, "succeeded", "Kicked.");
        assert.deepEqual((await b.sync()).inbox.run, []);
        await b.ack(command.id, "failed", "Late");
        assert.partialDeepStrictEqual((await a.sync({ inbox: -1 as never })).inbox?.sent?.[0] ?? (await w.store.command(command.id)), { status: "succeeded" });

        const toC = await a.session(c);
        await assert.rejects(a.queue({ id: randomUUID(), session: toC, action: "change_map", payload: { map: "facepunch.flatgrass" } }), refused("conflict", /can't change maps/));
        await a.endSession(session);
        await assert.rejects(a.queue(kick({ session })), refused("denied", /ended/));
      });

      it("keeps a risky command waiting until its own page is confirmed by the same person", async () => {
        const { w, a, b } = await pair(Route);
        const owner = new Browser(w, OWNER);
        const session = await a.session(b, OWNER, owner);
        const restart = { id: randomUUID(), session, action: "restart_server", payload: { delay: 10 } };
        const map = { id: randomUUID(), session, action: "change_map", payload: { map: "facepunch.construct" } };
        const { url, confirm } = await a.queue(restart);
        const second = await a.queue(map);
        assert.equal(confirm, true);
        assert.deepEqual((await b.sync()).inbox.run, [], "nothing runs before the page");

        const stranger = new Browser(w, steamId());
        assert.match(await stranger.open(url), /didn&#39;t confirm/);
        const page = await owner.open(url);
        assert.ok(page.includes("Restart the server after 10 seconds.") && page.includes("Beta") && page.includes("Alpha"), page);
        assert.match(await owner.press("https://evil.test"), /out of date/, "a form another site sends");
        await owner.open(url);
        // The form of one command sent for the other
        owner.html = owner.html.replaceAll(restart.id, map.id);
        assert.match(await owner.press(), /out of date/);
        assert.deepEqual((await b.sync()).inbox.run, []);

        await owner.open(url);
        assert.match(await owner.press(), /Confirmed/);
        assert.deepEqual((await b.sync()).inbox.run.map((r: Json) => r.id), [restart.id]);
        assert.match(await owner.open(url), /nothing to confirm/);

        await b.ack(restart.id, "running", "Restarting");
        assert.equal((await w.store.command(restart.id))?.status, "running", "not done until it is back");
        b.started = w.now;
        await b.sync();
        assert.equal((await w.store.command(restart.id))?.status, "succeeded");

        w.now += 2 * 60_000 + 1;
        await b.sync();
        assert.equal((await w.store.command(map.id))?.status, "expired");
        assert.match(await owner.open(second.url), /nothing to confirm/);
      });
    });
  }

  describe(`${name}, syncing`, () => {
    it("answers next_poll_ms by host mode, budget, servers and players", async () => {
      const w = await world();
      const a = await new GameServer(w).link("Alpha");
      const interval = async (players = 4) => (await a.sync({ players })).next_poll_ms;
      assert.equal(await interval(), 15_000);
      assert.equal(await interval(0), 120_000);
      const day = new Date(w.now).toISOString().slice(0, 10);
      await w.store.count(day, 63_900);
      assert.equal(await interval(), 15_000);
      await w.store.count(day, 200);
      assert.equal(await interval(), 45_000);
      await w.store.count(day, 8_000);
      assert.equal(await interval(), 90_000);
      w.now += 12 * 3_600_000 + 1000;
      assert.equal(await interval(), 15_000, "a new day in UTC");
      await a.owner("change_config", { host_mode: "cf_paid" });
      assert.equal(await interval(), 5_000);
      assert.equal(await interval(0), 120_000);
      await a.owner("change_config", { host_mode: "self_hosted" });
      assert.equal(await interval(), 3_000);
      assert.equal(await interval(0), 60_000);

      const free = (servers: number) => nextPollMs({ host_mode: "cf_free", daily_budget: 80_000, base_poll_ms: 15_000, active_servers: servers }, 0, true);
      assert.deepEqual([13, 14, 50].map(free), [15_000, 15_120, 54_000]);
    });

    it("applies a long batch in one step, once, and refuses only the changes that are wrong", async () => {
      const w = await world();
      const a = await new GameServer(w).link("Alpha");
      const b = await new GameServer(w).link("Beta");
      const { cursor } = await b.sync();
      const changes = Array.from({ length: 200 }, (_, i) => ban(w, { reason: `Reason ${i} ${"✓".repeat(60)}` }));
      const lifted = changes[7];
      const wrong = ban(w, { steam: "Ralph" });
      const params = await a.syncParams({ changes: [...changes, revoke(lifted.id), wrong] });
      assert.ok(Number(params.find(([k]) => k === "c")![1]) > 1, "it takes several pieces");
      const query = `sync?${[...params, ["n", "0".repeat(32)], ["t", w.now]].map(([k, v]) => `${k}=${v}`).join("&")}`;
      const answer = await a.raw(`${query}&sig=${hmac(a.token, query)}`);
      assert.deepEqual(answer.refused.map((r: string[]) => r.slice(0, 2)), [[wrong.id, "bad"]]);
      assert.ok(answer.cursor > cursor, "the answer also carries what is new");
      const seq = (await w.store.glance(a.id, "")).seq;
      await assert.rejects(a.raw(`${query}&sig=${hmac(a.token, query)}`), refused("pieces"), "sent again");

      const got: Json[] = [];
      for (let since = cursor, more = true; more; ) {
        const page = await b.sync({ since });
        got.push(...(page.punishments ?? []));
        ({ cursor: since, more } = page);
      }
      assert.equal(got.length, 200);
      assert.equal(new Set(got.map((p) => p.id)).size, 200);
      assert.equal(got.find((p) => p.id === lifted.id)!.revoked, true);
      assert.equal((await w.store.server(a.id))!.punishment_count, 200);
      assert.equal((await w.store.glance(a.id, "")).seq, seq);
    });

    it("loads everything in force in pages while it changes, losing and doubling nothing", async () => {
      const w = await world();
      const a = await new GameServer(w).link("Alpha");
      const total = 1_230;
      const all = Array.from({ length: total }, () => ban(w));
      for (let i = 0; i < total; i += 400) await a.sync({ changes: all.slice(i, i + 400) });
      await a.sync({ changes: [ban(w, { expires: w.now + 1000 }), revoke(all[0].id)] });
      w.now += 2000;
      const b = await new GameServer(w).link("Beta");
      const plan = await b.load();
      const marks = [0, ...plan.marks, plan.seq];
      assert.equal(marks.length, 4);
      const [first] = await Promise.all([b.load(marks[0], marks[1])]);
      // Between two pages: one that was read is lifted, one that wasn't too, and a new one arrives
      const fresh = ban(w);
      await a.sync({ changes: [revoke(all[1].id), revoke(all[total - 1].id), fresh] });
      const rest = await Promise.all(marks.slice(1, -1).map((from, i) => b.load(from, marks[i + 2])));
      const known = new Map<string, Json>();
      const take = (rows: Json[]) => rows.forEach((p) => p.seq > (known.get(p.id)?.seq ?? 0) && known.set(p.id, p));
      for (const page of [first, ...rest]) take(page.punishments);
      let since = plan.seq;
      for (let more = true; more; ) {
        const page = await b.sync({ since });
        take(page.punishments ?? []);
        ({ cursor: since, more } = page);
      }
      const inForce = [...known.values()].filter((p) => !p.revoked).map((p) => p.id).sort();
      assert.deepEqual(inForce, [...all.slice(2, -1), fresh].map((c) => c.id).sort());
    });

    it("never shows a number to a reader before a lower one, with many writers at once", async () => {
      const w = await world();
      const servers = await Promise.all(["Alpha", "Beta", "Gamma", "Delta"].map((n) => new GameServer(w).link(n)));
      const seen = new Set<string>();
      let since = 0;
      let writing = true;
      const read = async () => {
        for (let last = false; ; last = !writing) {
          const got = await w.store.changes(since, 7);
          for (const p of got.punishments) seen.add(p.id);
          since = got.cursor;
          if (last && !got.more) return;
          await new Promise((next) => setImmediate(next));
        }
      };
      const ids: string[] = [];
      const write = Promise.all(
        servers.map(async (server) => {
          for (let i = 0; i < 12; i++) {
            const change = ban(w);
            ids.push(change.id);
            await server.change(change);
          }
        }),
      ).then(() => (writing = false));
      await Promise.all([read(), write]);
      assert.deepEqual([...seen].sort(), ids.sort());
    });

    it("lets no batch slip in after its server was removed and rolled back", async () => {
      const w = await world();
      const a = await new GameServer(w).link("Alpha");
      const bad = await new GameServer(w).link("Beta");
      const changes = Array.from({ length: 20 }, () => ban(w));
      const owner = new Browser(w, OWNER);
      await owner.open((await a.ask("revoke_server", { server: bad.id, window: "all" })).url);
      await Promise.allSettled([...changes.slice(0, 10).map((c) => bad.change(c)), owner.press(), ...changes.slice(10).map((c) => bad.change(c))]);
      const left = (await w.store.punishments(changes.map((c) => c.id))).filter((p) => !p.revoked);
      assert.deepEqual(left, []);
      assert.equal((await a.load()).config.active_servers, 1);
    });

    it("holds a request open until something changes, but not for an empty server", async () => {
      const w = await world();
      const a = await new GameServer(w).link("Alpha");
      const b = await new GameServer(w).link("Beta");
      const { cursor, inbox } = await b.sync();
      const change = ban(w);
      w.onSleep = () => a.change(change);
      const started = w.now;
      const got = await b.sync({ since: cursor, inbox: inbox.number, hold: 15_000 });
      assert.equal(got.punishments[0].id, change.id);
      assert.ok(w.now - started <= 2_100, "answered at the next look");
      w.slept = 0;
      await b.sync({ since: got.cursor, inbox: inbox.number, hold: 15_000 });
      assert.equal(w.slept, 15_000);
      w.slept = 0;
      await b.sync({ since: got.cursor, inbox: inbox.number, hold: 15_000, players: 0 });
      assert.equal(w.slept, 0);
    });

    it("writes a server's state only when it is worth a write, and never an older one over a newer", async () => {
      const w = await world();
      const a = await new GameServer(w).link("Alpha");
      const seen = async () => (await w.store.server(a.id))!;
      await a.sync({ players: 4 });
      const first = (await seen()).last_seen_at;
      for (let i = 0; i < 10; i++) (w.now += 15_000), await a.sync({ players: 4 });
      assert.equal((await seen()).last_seen_at, first, "nothing new in ten syncs, nothing written");
      const stale = await a.syncParams({ players: 4 });
      const at = w.now;
      w.now += 100_000;
      await a.sync({ players: 4 });
      assert.ok((await seen()).last_seen_at > first);
      a.remote = false;
      w.now += 1000;
      await a.sync({ players: 5 });
      assert.equal((await seen()).remote_enabled, false);
      await a.get("sync", stale, a.token, at);
      assert.equal((await seen()).remote_enabled, false, "a repeated old request can't turn it on again");
    });

    it("asks for a new load when the cursor is from another database", async () => {
      const w = await world();
      const a = await new GameServer(w).link("Alpha");
      assert.equal((await a.sync({ since: 9_999 })).reset, true);
    });
  });

  describe(`${name}, signing`, () => {
    it("refuses altered, unsigned, old and repeated requests, and never repeats a secret", async () => {
      const w = await world();
      const a = await new GameServer(w).link("Alpha");
      const query = `history?w=${a.id}&q=${OWNER}&n=${"a".repeat(32)}&t=${w.now}`;
      const signed = `${query}&sig=${hmac(a.token, query)}`;
      await a.raw(signed);
      await assert.rejects(a.raw(signed.replace(`q=${OWNER}`, `q=${steamId()}`)), refused("auth"));
      await assert.rejects(a.raw(query), refused("bad"));
      await assert.rejects(a.raw(`${query}&sig=${hmac(sha256(a.token), query)}`), refused("auth"), "the stored hash is no key");
      await assert.rejects(a.get("history", [["w", a.id], ["q", OWNER]], a.token, w.now - 6 * 60_000), refused("clock"));

      const change = staff(steamId(), "moderator");
      await a.change(change);
      await a.change(staff(change.steam, "admin"));
      await a.change(change);
      assert.equal((await a.load()).staff[0].rank_id, "admin", "an old change sent again doesn't undo a newer one");

      const everything = JSON.stringify([await a.load(), await a.sync({ list: OWNER }), await w.store.servers()]);
      for (const secret of [a.token.split(".")[1], SECRETS.pairingSecret, await w.store.signingKey("x")]) assert.ok(!everything.includes(secret));
    });

    it("makes one signing key for two backends that start at the same time, and prefers TOKEN_SECRET", async () => {
      const store = await open();
      const worlds = [new World(store), new World(store)];
      const starts = await Promise.all(worlds.map((w) => new GameServer(w).startPair("Alpha")));
      for (const [i, w] of worlds.entries()) {
        // Each started by one, finished and used at the other
        const other = worlds[1 - i];
        const browser = new Browser(other, OWNER);
        await browser.open(starts[i].url);
        assert.match(await browser.press(), /is linked/);
        for (const at of [w, other]) assert.equal((await Object.assign(new GameServer(at), { id: starts[i].server_id, token: starts[i].token }).sync()).ok, true);
      }
      const own = new World(store, "cf_free", { ...SECRETS, tokenSecret: "a-token-secret-of-32-characters-or-more" });
      await assert.rejects(Object.assign(new GameServer(own), { id: starts[0].server_id, token: starts[0].token }).sync(), refused("auth"));
      await new GameServer(own).link("Gamma");
    });

    it("says which setting is wrong", async () => {
      const w = new World(await open(), "cf_free", { ...SECRETS, tokenSecret: "short" });
      await assert.rejects(new GameServer(w).startPair("Alpha"), refused("setup", /TOKEN_SECRET/));
    });
  });

  describe(`${name}, remote management`, () => {
    const pairWithSession = async () => {
      const { w, a, b } = await pair(GameServer);
      const owner = new Browser(w, OWNER);
      return { w, a: a as GameServer, b, owner, session: await a.session(b, OWNER, owner) };
    };
    const say = (session: string) => ({ id: randomUUID(), session, action: "broadcast_message", payload: { text: "Hello" } });

    it("shows a server's state to those who may look, and asks it for details only meanwhile", async () => {
      const { w, a, b } = await pair(GameServer);
      const details = { modules: [["chat", "Chat", "1.0.0", 1]], players: [[steamId(), "Ana", 23, "player"]], maps: [["facepunch.flatgrass", "Flatgrass"]] };
      const quiet = await b.sync();
      assert.equal(quiet.inbox.viewed, false);
      const look = (steam: string) => a.sync({ looks: [["a".repeat(32), b.id, steam, 0, "inspect"]] });
      assert.match((await look(steamId())).looks[0].refused, /can't look/);
      assert.equal((await b.sync({ inbox: quiet.inbox.number })).inbox, undefined);
      await look(OWNER);
      assert.equal((await b.sync({ inbox: quiet.inbox.number })).inbox.viewed, true);
      assert.equal((await b.sync({ players: 0 })).next_poll_ms, 15_000, "it listens while someone looks, also when empty");
      w.now += 1000;
      await b.sync({ players: 18, details });
      const { live } = (await look(OWNER)).looks[0];
      assert.partialDeepStrictEqual(live, { online: true, player_count: 18, max_players: 32, current_map: "facepunch.flatgrass", tickrate: 50, details });

      b.remote = false;
      w.now += 1000;
      await b.sync({ players: 18 });
      assert.match((await look(OWNER)).looks[0].refused, /off on Beta/);
      const off = (await a.sync({ list: OWNER })).live.find((s: Json) => s.server_id === b.id);
      assert.partialDeepStrictEqual(off, { online: true, current_map: "", details: null, max_players: 32 });
      const row = (await a.sync()).servers.find((s: Json) => s.server_id === b.id);
      assert.partialDeepStrictEqual(row, { remote_enabled: false, gamemode: "", abilities: [] });
    });

    for (const Route of [GameServer, Tool]) {
      it(`carries a window's messages both ways, in order, to nobody else (${Route.name})`, async () => {
        const { w, a, b } = await pair(Route);
        const c = await new GameServer(w).link("Gamma");
        const view = "b".repeat(32);
        const look = (got: number, more: Json = {}) => a.sync({ inbox: -1, looks: [[view, b.id, OWNER, got, "home,players"]], ...more });
        await look(0, { asks: [[view, '{"op":"hello"}'], [view, '{"op":"page","id":1}']] });
        const [asked] = (await b.sync()).inbox.views;
        assert.partialDeepStrictEqual(asked, { view, steam: OWNER, sections: "home,players", mail: [[1, JSON.stringify(['{"op":"hello"}', '{"op":"page","id":1}'])]] });
        await c.sync({ shows: [[view, "forged"]], heard: [[view, 99]] });
        await b.sync({ heard: [[view, 1]], shows: [[view, "one"]] });
        await b.sync({ shows: [[view, "two"]] });
        assert.deepEqual((await b.sync()).inbox.views[0].mail, [], "taken in, so not sent again");
        const [first] = (await look(0)).looks;
        assert.deepEqual(first.mail, [[1, '["one"]'], [2, '["two"]']]);
        assert.deepEqual((await look(1)).looks[0].mail, [[2, '["two"]']], "one that was lost comes again");
        const { number } = (await a.sync({ inbox: -1, list: OWNER })).inbox;
        w.slept = 0;
        assert.equal((await look(1, { inbox: number, hold: 15_000 })).looks[0].mail.length, 1);
        assert.equal(w.slept, 0, "one that waits isn't held back, though its news was already heard");
        assert.deepEqual((await look(2)).looks[0].mail, []);
        await a.sync({ closed: [view] });
        assert.deepEqual((await b.sync()).inbox.views, []);
        assert.deepEqual((await b.sync({ shows: [[view, "three"]] })).gone, [view], "nobody looks any more");
      });
    }

    it("changes settings and ranks only as commands confirmed on a page that lists them", async () => {
      const { a, b, owner, session } = await pairWithSession();
      const settings = { id: randomUUID(), session, action: "change_settings", payload: { changes: [["chat.slow", "5", "10"], ["server.motd", "", "<b>Hi</b>"], ["chat.blocked", "a", "spam", "add"]] } };
      const { url } = await a.queue(settings);
      const page = await owner.open(url);
      assert.ok(page.includes("chat.slow") && page.includes("5  →  10") && page.includes("Add spam") && page.includes("&#60;b&#62;Hi") && !page.includes("<b>"), page);
      await owner.press();
      assert.deepEqual((await b.sync()).inbox.run[0].payload, settings.payload);
      await assert.rejects(a.queue({ ...settings, id: randomUUID(), action: "change_rank", payload: { command: "storage", arguments: ["disconnect"] } }), refused("bad"));

      // A network rank from a server that isn't the main one: the owner only, and only on the page
      const mod = steamId();
      const change = { id: randomUUID(), action: "change_staff", payload: { steam: mod, name: "Mod", rank: "moderator", scope: "global", servers: [] }, steam: OWNER, name: "Owner" };
      await assert.rejects(b.queue({ ...change, steam: steamId() }), refused("denied", /Only the network owner/));
      const asked = await b.queue(change);
      assert.deepEqual((await b.load()).staff, []);
      await owner.open(asked.url);
      await owner.press();
      assert.equal((await a.load()).staff[0].steam_id, mod);
    });

    it("isolates a server with remote management off", async () => {
      const { w, a, b, session } = await pairWithSession();
      const command = say(session);
      await a.queue(command);
      b.remote = false;
      w.now += 1000;
      const got = await b.sync();
      assert.deepEqual(got.inbox.run, []);
      assert.equal((await w.store.command(command.id))?.status, "cancelled");
      await assert.rejects(a.queue(say(session)), refused("denied", /ended/));
      await assert.rejects(a.openSession(b.id, OWNER), refused("conflict", /off on Beta/));
      const change = ban(w);
      await a.change(change);
      assert.ok((await b.sync()).punishments.some((p: Json) => p.id === change.id), "bans still arrive");
    });

    it("drops a command for an offline server after 60 seconds, and waits for a slow check-in of one that is online", async () => {
      const { w, a, b, session } = await pairWithSession();
      w.now += 10 * 60_000 - 1000;
      const offline = say(session);
      await a.queue(offline);
      w.now += 59_000;
      await a.sync();
      assert.equal((await w.store.command(offline.id))?.status, "queued");
      w.now += 1_001;
      const { inbox } = await a.sync();
      assert.partialDeepStrictEqual(inbox.sent.find((c: Json) => c.id === offline.id), { status: "expired" });
      assert.deepEqual((await b.sync()).inbox.run, [], "a server that comes back doesn't run it");

      w.now += 1000;
      await b.sync({ players: 0 });
      const slow = say(await a.session(b));
      await a.queue(slow);
      w.now += 119_000;
      assert.deepEqual((await b.sync({ players: 0 })).inbox.run.map((c: Json) => c.id), [slow.id]);
    });

    it("refuses actions it doesn't know, also names every object has", async () => {
      const { w, a, b, session } = await pairWithSession();
      for (const action of ["delete_everything", "constructor", "toString", "__proto__"]) {
        const command = { ...say(session), action };
        await assert.rejects(a.queue(command), refused("bad", /action/), action);
        assert.equal(await w.store.command(command.id), null, action);
      }
      assert.deepEqual((await b.sync()).inbox.run, []);
      await assert.rejects(a.ask("change_config", { host_mode: "constructor" }), refused("bad", /host mode/));
      const known = say(session);
      await a.queue(known);
      assert.equal((await b.sync()).inbox.run[0].id, known.id);
    });

    it("ends a session that is idle, old, over its limit, or whose owner lost the rank", async () => {
      const { w, a, b, session } = await pairWithSession();
      for (let i = 0; i < 20; i++) await a.queue(say(session));
      await assert.rejects(a.queue(say(session)), refused("limit"));
      await assert.rejects(a.queue(say(session)), refused("denied"));
      assert.ok((await a.load()).audit.some((e: Json) => e.action === "remote_limit"));

      const idle = await a.session(b);
      w.now += 10 * 60_000 + 1;
      await assert.rejects(a.queue(say(idle)), refused("denied"));

      const old = await a.session(b);
      for (let i = 0; i < 3; i++) (w.now += 9 * 60_000), await a.queue(say(old));
      w.now += 3 * 60_000 + 1;
      await assert.rejects(a.queue(say(old)), refused("denied"));

      const mod = steamId();
      await a.change({ op: "ranks", id: randomUUID(), permissions: { moderator: ["network.remote_manage"] }, actor: OWNER, actor_name: "" });
      await a.change(staff(mod, "moderator", { scope: "scoped", servers: [b.id] }));
      const theirs = await a.session(b, mod);
      await b.sync();
      await a.queue(say(theirs));
      await assert.rejects(a.queue({ ...say(theirs), action: "restart_server", payload: {} }), refused("denied"), "restarting is a permission of its own");
      await assert.rejects(b.openSession(a.id, mod), refused("denied"), "the rank counts on its servers only");
      await a.change(staff(mod, ""));
      await assert.rejects(a.queue(say(theirs)), refused("denied"));
    });

    it("confirms a server's own action on the page, for that server and person only", async () => {
      const { w, a, owner } = await pairWithSession();
      const own = { id: randomUUID(), action: "toggle_module", payload: { module: "chat", enabled: false }, steam: OWNER, name: "Owner" };
      const { url } = await a.queue(own);
      assert.deepEqual((await a.sync()).inbox.run, []);
      assert.match(await new Browser(w, steamId()).open(url), /didn&#39;t confirm/);
      assert.match(await owner.open(url), /This server: Alpha/);
      await owner.press();
      assert.deepEqual((await a.sync()).inbox.run.map((c: Json) => c.id), [own.id]);
      await assert.rejects(a.queue({ ...own, id: randomUUID(), action: "kick_player", payload: { steam: steamId() } }), refused("denied"));
    });

    it("asks for the page on every action when the network says so", async () => {
      const { a, b, session } = await pairWithSession();
      await a.owner("change_config", { confirm_all: true });
      assert.equal((await a.queue(say(session))).confirm, true);
      assert.deepEqual((await b.sync()).inbox.run, []);
    });
  });
}
