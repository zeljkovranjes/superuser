# Status (working file, deleted at the end)

Contract: the specs and briefs `superuser-network{,-remote,-panel}-{spec,brief}.md`. The panel brief wins over the remote brief,
which wins over the first brief. Work alone, only in this worktree, never touch `/home/chomnr/superuser-ui-4VnRAu`.

## Done

- Backend: adapter interface, API, both routes, D1 / SQLite / memory adapters, suite (112 tests), Docker files, host READMEs, deploy
  button folder (`cloudflare/` is complete on its own, `npm run bundle` / `npm run check`).
- In game: linking, sync, outbox, network punishments and ranks, `/network` command, remote management on the host. An empty linked
  dedicated server starts Superuser in any game (`Engine/Host/SuperuserGameBoot.csx`).
- UI: Network page (4 tabs, unlinked state), Server page, scope toggle, history on all servers, log origin, panel switcher with
  banner. `SUNetGate.Over( control, data, command )` turns a control off while another server is shown; the list of what may be used
  is `Core/Linked/SUNetRemoteRules.csx`.
- `addon/dev/check.sh`, `check-sandbox-types.sh`, `build-any-game.sh`, `npm test`, `npm run check` and `npm run boundary` pass.
- Proofs with Sandbox + Sandbox on VM2, see `PROOF.md`, which also names what has not been run.

## Next

1. Whatever `PROOF.md` lists as not run
2. Look at the shots of every tab at 1440p and 4K again after any change to the styles
3. Delete this file

## File map

- `src/adapter.ts` contract, `api.ts` every operation, `route.ts` PNG and JSON routes, `steam.ts` + `page.ts` sign-in and confirm
  pages, `poll.ts` intervals and when state is written, `pack.ts` wire order of rows, `token.ts` secrets
- `adapters/sql.ts` shared SQL; `worker/d1.ts`, `selfhosted/sqlite.ts` drivers; `test/memory.ts` non-SQL adapter
- `test/suite.ts` the suite, `test/client.ts` test game server / tool / browser, `test/adapters.test.ts` runs all three
- Local runs: `test/steam.ts` (stand-in Steam, port 8390), `test/selfhosted.ts`, `test/worker.ts` + `test/wrangler.toml`,
  `test/browse.ts <url> <steam id> [cookie file] [look]` presses a page's button. Test secrets are in `test/wrangler.toml`.

## Commands

- `cd services/network && npm install && npm run check && npm run boundary && npm test` (about 20 s)
- `npm run dev:steam`, `npm run dev:selfhosted` (8080), `npm run dev:cloudflare` (8443)
- Game: `addon/dev/check.sh`, `check-sandbox-types.sh`, `build-any-game.sh <dir outside the checkout>`, and
  `dev/addon-names.sh` after adding or renaming scripts
- VM2: `ssh vm2`, `addon/dev/sbreen-vm2.sh` (create, start DIR [yard], call DIR server run_csharp, viewport, capture, destroy).
  No node on VM2 (use the node:26-alpine image). 17 GB free, one server about 9 GB: hardlink the second (`cp -al`) with its own
  data, logs, config; keep 4 GB free. Do not touch pid 1010212. Yard needs `yard.scene_c` compiled once with sbox-dev under Xvfb.
- Commits: eval `commit` namespace, subjects at most 72 characters, no AI attribution

## Backend decisions

- Three secrets: OWNER_STEAM_ID, PAIRING_SECRET, TOKEN_SECRET. Token = `{server_id}.{HMAC(TOKEN_SECRET, id + salt)}`; database
  holds salt and SHA-256. Game requests are HMAC-signed with the token, `pair/start` with the pairing secret, owner actions carry a
  second proof `p`. `POST /pair` works after the Steam sign-in, like the game.
- One counter `network_config.seq` numbers every row in the transaction that writes it, so one cursor covers all tables.
- `audit_log.id` is the change id: that is what makes a repeated change do nothing, and an owner proof single-use.
- Rollback goes by `received_at` (backend clock), so a hacked server can't date its bans out of the window.
- Removed staff stay as a row with `rank_id` "" so that every server hears of it.
- Held requests: `h` up to 15 s, looks every 2 s (Cloudflare) or 200 ms (self-hosted), not for empty servers nobody looks at. `next_poll_ms` is the
  spec's formula, counted from the send. Free plan: 45 s from 80%, 90 s from 90% of the budget.
- `last_seen_at` written every 4 min on Cloudflare, 10 s self-hosted, at once on map change, restart, empty or not empty.
- Commands: `waiting` (page, 2 min) `queued` `running` `succeeded` `failed` `expired` `cancelled`. Risky: restart_server, change_map,
  toggle_module, change_settings, change_rank. A server's own actions (Confirm local actions with Steam) are commands to itself without
  a session. `change_staff` from a server that isn't the main one: network owner only, done by the backend once confirmed.
- Panel: a `view` (id made by the viewing server) is a mailbox in both directions. Bodies are JSON lists of the menu's own messages
  (`hello`, `page`, `log` one way; `state`, `page`, `log` the other). `looks` in `v` keep it open for 60 s. `heard` / `got`
  acknowledge. `sections` says which parts the target sends. `inspect` is the quick-look drawer.
- `profile` carries `version` and `format`: another format opens the panel read-only.
- The deploy button copies `cloudflare/` alone: `npm run bundle` writes `worker.js` and its migrations, `npm run check` fails when
  they are old. Without TOKEN_SECRET the key is made from PAIRING_SECRET (`tokenSecretOr`). Vanished staff are never in remote lists.

## In-game decisions

- New code in `Core/Linked` (engine-free, tested) and `Engine/Linked`, UI in `UI/Network`. `Core/Network` already exists for something else.
- Local ledger keeps this server's own punishments (at most 5,000). Network punishments live in a separate book with its own files,
  because a network can hold 10,000 and more. Enforcement asks both.
- Outbox by comparison: a ledger record with a network scope whose state differs from the book's copy of it is what still has to be
  sent. The scope is a field on the ledger record, so record and outbox entry are one journal write and survive a crash together.
  Refused with `denied`: the scope becomes "here" and it is sent again. Staff changes use a small journaled module file.
- Token in `superuser/private/network.cfg`, next to `remote.cfg`: never exported, mirrored or logged.
- One request budget shared by the storage, Registry and network links (4 in flight, 40 per 10 s, 110 per minute).
- Expiry on the target counts from when the request was sent, plus `expires_in`. Finished command ids are kept in a journaled file,
  written before a command runs.
- `run_command` runs through the normal dispatcher as that Steam ID without a connection, from a short allowed list.
- Remote panel provider: `SuperuserMenuFeed` for the viewer, a `SuperuserMenuSubscriber` without a connection on the target.

## Test rig on VM2 (rebuild it when needed)

Two dedicated servers with their own data and two clients, all from one install (hardlinks), `-nosteam`, linked to the backend in a
container with `test/steam.ts` as the stand-in for Steam. `ssh vm2`; keep 4 GB of the disk free: the map `facepunch.construct` alone
downloads 366 MB. `addon/dev/sbreen-vm2.sh` shows how a server and a client are started and called. For Signal Yard, open
`addon/Tests/TestGame` with the output of `build-any-game.sh` in its `Assets` once in the editor so that `yard.scene_c` exists.
