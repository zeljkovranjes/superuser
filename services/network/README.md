# Superuser network

Link two or more game servers into one private community: a ban, gag or warning made on one counts on all of them,
network staff have their rank everywhere you choose, and you can look after a linked server from another one. You run
the backend yourself. There is no website and no central service.

| Folder | What it is |
|---|---|
| [`cloudflare/`](cloudflare/) | The backend on Cloudflare Workers with a D1 database, ready to deploy with one button. The free plan is enough. |
| [`selfhosted/`](selfhosted/) | The same backend as a small server with a SQLite file, for Docker, Podman or plain Node.js. |
| [`worker/`](worker/) | The source of `cloudflare/worker.js`. `npm run bundle` makes it. |
| [`src/`](src/) | The API both run. It holds no database code: only [`src/adapter.ts`](src/adapter.ts) says what it needs. |
| [`adapters/`](adapters/) | The SQL that D1 and SQLite share. |
| [`migrations/`](migrations/) | The tables of both. |
| [`test/`](test/) | The test suite, which runs against any adapter. |

## What works without the backend

Every game server keeps its own copy of the network's bans, gags, warnings and staff. Joining, chatting and staff
actions never wait for the backend. While it can't be reached:

- everything already known stays in force,
- new bans, gags, warnings and lifts apply on that server at once and are sent when the backend is back,
- removals made elsewhere arrive only once it is back.

## Setting it up

1. Start a backend: [on Cloudflare](cloudflare/README.md) or [on your own machine](selfhosted/README.md). It needs two
   values: `OWNER_STEAM_ID` (your 17-digit Steam ID) and `PAIRING_SECRET` (a long random password you type to link a server).
   Changing the pairing secret later doesn't touch the servers that are linked.
2. Join your server as its owner. Open the Superuser menu, then **Network**. Enter the address and the pairing secret
   and press **Verify with Steam & Link Server**. A page opens in the Steam overlay: check that it shows the same code as
   the game and sign in. Nobody else's Steam account can link a server, even with the pairing secret.
   Starting a link is all the pairing secret is good for: every server you type it into could keep it.
3. Do the same on the next server. The first one linked is the **main server**: network ranks are given and removed
   there. You can choose another one in the Network menu.

### Addresses the game can reach

Scripts in s&box can only fetch pictures from addresses the engine allows:

- `https://` and a public host name: always.
- `http://localhost` on port 80, 443, 8080 or 8443: when **Allow Local/LAN Network Host** is on in the Network menu.
- An IP address or a name in your own network: only when that setting is on **and** the game server was started with
  `-allowlocalhttp`. The setting alone can't override the engine.

Plain `http://` is not encrypted. Anyone on that network can read and change the answers, so use it only on a machine or
network you trust.

## What to know before you rely on it

- **A server is trusted for its own staff.** When a server sends a ban it also says who made it. The backend checks that
  person's rank, but a server that has been taken over can lie about the name. Revoke it: its key stops working with
  the same step that undoes its recent bans.
- **A server can only undo its own punishments** for the whole network. `/unban` on another server lets the player back in
  there only. The network owner can undo anything.
- **What only the network owner does is confirmed on a page in the Steam overlay**: removing a server, undoing another server's
  punishment, changing the network's settings or its main server, ending a remote session between two other servers, and network
  ranks from a server that isn't the main one. The page says what will happen, with names and numbers. Read it before you press
  Confirm: any linked server can ask for it, and nothing happens until you confirm it with your own Steam account.
- **The main server decides who is network staff** and what their ranks may do. Someone who takes it over can make their own Steam
  account staff of the whole network. Make the server you protect best the main one.
- **The backend's database is as private as a password.** It holds the key that signs for the servers and for your sign-in. Someone
  who copies it could act as a server or as you. Set the optional `TOKEN_SECRET` before you link the first server to
  keep the key out of the database.
- **Owners are never affected** by a network ban or gag, and being an owner is never shared.
- **IP bans** are shared as normal bans, without the address.
- **The first look at an empty server takes a while.** It checks in once a minute (every 2 minutes on Cloudflare), so its panel can
  stay empty that long, and says so. A server with players shows up within about a second (up to about 10 s on Cloudflare's free
  plan). While somebody looks at it, an empty server answers as fast as a full one.
- **Looking at a server** needs no Steam sign-in, so a server that has been taken over could read what the panel shows of the
  others: players, bans and history, ranks and their members, modules and settings. It never gets secrets, owners' own
  settings, addresses, reports, staff notes, chat or screenshots. Turn off **Remote management** on a server to hide its panel.
- **A remote session** (below) lets the server it was opened on kick or message players on that one other server while it
  is open. Restarts, map changes and module switches can't be done that way. You see open sessions in the Network
  menu and can end them.
- **Actions on the server you play on never ask for Steam.** A server's owner can turn on **Confirm local actions with
  Steam** there, off by default: then its own restarts, map changes and module switches need the confirmation page too.
  That helps against mistakes and misused staff accounts. It can't protect a server that is itself hacked.

---

## Protocol (version 1)

There are two ways in, with the same handlers behind them:

- **The game route**: signed `GET` requests answered as PNG pictures. Game servers use nothing else, because scripts in
  s&box can't make any other request.
- **The JSON route**: ordinary REST for your own tools.

All times are milliseconds since 1970 (UTC). Ids of changes and commands are 1 to 64 lowercase hex digits and dashes,
made by the sender. They make every write safe to repeat: a change that was applied is never applied again.

### Signing

The game route uses the signing, the picture format, the text rules and the answer rules of the
[remote storage protocol](../storage/README.md#protocol-version-1), unchanged:

```
{address}/v1/{request}?{parameters}&n={nonce}&t={time}&sig={signature}
```

`sig` is the HMAC-SHA256 of `{request}?{everything before &sig=}`. The key is the **server token**, except for
`pair/start`, which is signed with the pairing secret. Neither ever appears in an address.

A server token is `{server_id}.{64 hex digits}`. The digits are
`HMAC(key, "superuser/network/server/v1\n" + server_id + "\n" + salt)`. The key is 32 random bytes that the backend makes on
first use and keeps in its database, or `TOKEN_SECRET` when that is set. It also signs the sign-in cookies and the forms of the
pages, and never appears in an answer. Nothing is made from the pairing secret. For each server the database holds the salt and
the SHA-256 of the token. Revoking a server takes effect with the same transaction that marks it.

Refusals are `{"ok":false,"code":"...","error":"A sentence for people."}`:

| code | HTTP (JSON route) | meaning |
|---|---|---|
| `setup` | 503 | The backend is missing one of its settings. |
| `auth` | 401 | The signature, token or pairing secret is wrong. |
| `revoked` | 401 | The key was right, but the owner removed this server. |
| `clock` | 400 | The request is more than five minutes from the backend's clock. |
| `bad` | 400 | Something is missing or malformed. |
| `denied` | 403 | Not allowed for this person or server. |
| `missing` | 404 | No such thing. |
| `conflict` | 409 | It can't be done now (the action isn't supported there, remote management is off, ...). |
| `pieces` | 409 | Part of an upload is missing. Send it again. |
| `limit` | 429 | Too many. |
| `busy` | 503 | The database or Steam didn't answer. Try again. |

### Linking a server

1. `pair/start` with `steam` (who asks), `name` and `address` (base64url), signed with the pairing secret. Refused with
   `denied` unless `steam` is `OWNER_STEAM_ID`. The answer holds `server_id`, `token`, `code` (six digits) and `url`.
   The token does nothing yet.
2. The owner's client opens `url` in the Steam overlay. The page shows the same code and sends them to Steam. The
   backend asks Steam itself whether the sign-in is real (OpenID `check_authentication`) and compares the Steam ID with
   `OWNER_STEAM_ID`. Only then is the server added.
3. `pair/poll` with `w` and `device`, signed with the token, answers `{"linked":false}` until then. After five minutes it
   answers `auth`.

If Steam can't be reached the sign-in fails with a message. The Steam ID a game server sends is never enough.

### `sync`

One request sends changes and receives them.

| parameter | |
|---|---|
| `w` | server id |
| `s` | cursor: the last `seq` this server has |
| `x` | the last `inbox` number it has, or `-1` to ask for the inbox in any case |
| `h` | milliseconds the backend may hold the request open, 0 to 15000 |
| `v` | `-`, or base64url of what people here look at: `{"list":"steam id","looks":[["view","server id","steam id",3,"home,players"]]}` |
| `b` | state, base64url of `[players, most players, started at, remote management 0\|1, tickrate, frame ms, map]` |
| `u` `i` `c` `d` | a batch: its number, this piece, how many pieces, the piece (as `records/push` does; at most 64). `c=0` for none |

Earlier pieces of a long batch travel as `piece` (`w u i c d`) in any order; the last one is the `sync`. A batch is
base64url of

```json
{"changes":[...],"acks":[["command id","succeeded","message"]],"profile":{...},"details":{...},
 "asks":[["view","message"]],"shows":[["view","message"]],"heard":[["view",3]],"closed":["view"]}
```

Its changes are applied in one atomic step. On the game route a change is a list of values instead, `["p", ...]`, in the order of
[`src/pack.ts`](src/pack.ts), so that more of them fit into a request. `profile` is the server's name, address, gamemode and what it supports.
`details` is its players, modules and maps, sent only while the answer says `viewed`.

The answer:

```json
{"ok":true,"cursor":812,"more":false,"next_poll_ms":15000,"now":1797500012345,
 "punishments":[...],"staff":[...],"servers":[...],"audit":[...],"config":{...},
 "refused":[["change id","code","why"]],"inbox":{"number":4,"viewed":false,"run":[...],"sent":[...],"sessions":[...],"views":[...]},
 "live":[...],"looks":[{"view":"...","live":{...},"mail":[[4,"message"]]}]}
```

`gone` lists the views of `shows` that nobody looks through any more. `config`, `inbox` and `live` are present only when they changed or were asked for. With `more`, ask again at once. With
`reset`, the cursor is from another database: load again. On the game route punishments, staff and log entries are lists of
values in the order of [`src/pack.ts`](src/pack.ts), which halves the picture the game has to read.

Changes:

| `op` | fields | |
|---|---|---|
| `punish` | `id type steam name reason expires created actor actor_name rank points everywhere` | `rank` is the rank the actor holds on this server |
| `amend` | `id punishment reason expires actor actor_name` | the origin server's own |
| `revoke` | `id punishment reason actor actor_name` | the origin server's own |
| `staff` | `id steam name rank scope servers actor actor_name` | main server only; `rank` `""` removes everywhere |
| `ranks` | `id permissions actor actor_name` | main server only: which rank holds which network permission |

A `steam` is any number of up to 20 digits, because servers without Steam number their players themselves. Only a sign-in proves one.

**Order.** Every change of the network has a `seq`. Numbers become visible in order, so "everything after my cursor" never
skips one. A backend may commit in parallel only if it keeps that promise (see the adapter rules).

**When to ask again.** `next_poll_ms` counts from the moment the request was *sent*. With `h`, the backend answers as soon
as something changed for this server, otherwise at the end of the hold. An answer that came early because of a change is
followed by the next request at once, at most four times per interval.

| mode | base | rule |
|---|---|---|
| `cf_free` | 15 s | `max(base, ceil(N * 86400000 / budget))`, budget 80,000 a day; at least 45 s from 80% of the budget, 90 s from 90%, until midnight UTC |
| `cf_paid` | 5 s | the same formula, budget 300,000 |
| `self_hosted` | 3 s | no budget |

`N` is the number of linked servers. A server with no players asks every 120 s (60 s when
self-hosted) or less often if the formula says so, and is not held, unless someone looks at it from another server. The game
server syncs at once when a player joins.

**Writes.** A sync writes nothing unless it carries changes. The state in `b` is stored when the server was not heard of for
four minutes (ten seconds when self-hosted), at once when it comes back, turns empty or not empty, changes map or restarts,
once a minute at most when only the number of players changed (less often with more than 13 servers), and with each sync
while someone looks at it. Request counts are collected and added in batches.

### `load`

For a new server, or after `reset`. `load` with `a=0` and `z=0` answers `seq`, `marks`, and the staff, servers, settings and
newest log entries. The marks cut everything still in force into pages; `load` with `a={from}` and `z={to}` answers one of them,
in any order and at the same time. Then `sync` continues from `seq`. A punishment changed meanwhile has a newer number: it is
missing from its page or replaced by the change, never lost, and storing it twice is harmless because the newest number wins.

### `history`

`w`, `q` (a Steam ID): every punishment of that player on every server, newest first, at most 200.

### `leave`

`w`. Unlinks the server that sends it.

### Remote management

A server reports what it can do (`abilities`: action and, when it can't, why in one sentence). The backend refuses to queue
anything else, and so does the server. Nobody guesses from the gamemode's name.

**Looking.** Someone who looks at another server has a **view**: 32 hex digits their server makes up, the target, their Steam ID,
the last message received and the open sections. Their network rank must hold `network.remote_view`. A view stays open while a
sync names it at least once a minute. The target hears of it in its inbox and sends its players, modules and maps only
meanwhile. Vanished staff are never in the list or the count.

**Panels.** A view carries messages both ways: `asks` to the server looked at, `shows` back. They are the messages Superuser's own
menu exchanges with its host, so the backend doesn't read them. Each side says how far it got (the fourth value of a look, and
`heard`); until then a message comes again. A server puts its `version` and the `format` of these messages into its profile.

**Sessions.** Before the first command, `remote/open` (`w`, `to`, `steam`, `name`) answers `code` and `url`. The staff member
signs in on that page as when linking. That opens a session for this Steam ID, from this server, to that one target: at most 30
minutes, 10 minutes without use, 20 commands a minute. Over the limit it ends and the network owner is told.

**Commands.** `remote/queue` (`w`, and `u i c d` as in `sync` with `{"id","session","action","payload"}`). The actor is the session's; nothing else in the
request can name one. `kick_player`, `broadcast_message` and `run_command` are queued. `restart_server`, `change_map` and
`toggle_module`, `change_settings` and `change_rank` become `waiting` until the same person confirms that one command on the backend's page
(`{address}/confirm?c={id}`), within two minutes. The page is written from the stored command.

`change_settings` carries `{"changes":[["key","value seen","new value","how"]]}`. `how` may be left out or be `reset`, `add` or `remove`
(one entry of a list), `rank:<rank>` (one rank's own value) or `reset:<rank>`. The target refuses all of them when a value is no
longer the one seen.

`restart_server` needs `network.remote_restart`, everything else `network.remote_manage`. Only `OWNER_STEAM_ID` has them until the main server gives them to a rank.
A scoped rank counts only for its servers.

| status | |
|---|---|
| `waiting` | for its confirmation, two minutes |
| `queued` | for the target's next check-in: 60 s, or, when the target is online and checks in later than that, 15 s after its next check-in |
| `running` | the target has it. It is offered again until the target answers, and the target remembers ids it started |
| `succeeded` `failed` `expired` `cancelled` | done, with a message |

`restart_server` stays `running` until the target checks in with a new start time, and fails after five minutes without.

**A server's own actions.** With **Confirm local actions with Steam** on, a server sends its own restarts, map changes and
module switches as commands to itself (`remote/queue` without a session, with `steam` and `name` in `d`). The page then says
"this server" and only that Steam ID can confirm. The action runs once it is confirmed.

**What only the network owner does** is asked for in the same way, from any linked server: `remote/queue` without a session, with
`steam` and `name`. It is refused unless `steam` is `OWNER_STEAM_ID`, which proves nothing yet: it always becomes `waiting`, and
only that Steam account can confirm it on the page. Then the backend does it, once.

| action | payload | the page also shows |
|---|---|---|
| `revoke_server` | `{"server":"...","window":"none\|1h\|24h\|7d\|all"}` | how many punishments it undoes |
| `revoke_punishment` | `{"punishment":"...","reason":"..."}` | the player, what it was given for, and by whom |
| `change_config` | `{"host_mode":"...","daily_budget":0,"base_poll_ms":0,"main_server_id":"...","confirm_all":false}`, each optional | each setting's old and new value |
| `change_staff` | `{"steam","name","rank","scope","servers"}` | the servers it counts on |
| `end_session` | `{"session":"..."}` | whose, from where to where |

The window goes back from the moment it was asked for, and by when a punishment reached the backend, not by the time the server
wrote on it.

`remote/cancel` (`w`, `c`: a command id) takes a command back that was sent from or to this server. `remote/end` (`w`, `c`: a session
id) ends a session from or to this server.

### JSON route

`Authorization: Bearer {server_token}`. Bodies and answers are JSON. What only the network owner does carries `id steam_id
actor_name` in the body and answers `confirm` and the `url` of its page.

| request | |
|---|---|
| `POST /pair` | `owner_steam_id pairing_secret name address`: answers `server_id server_token code url device`; the token works after the Steam sign-in at `url` |
| `GET /pair?device=` | with that token: `{"linked":true}` once it is done |
| `GET /sync?since=&players=&wait=` | as `sync`, receiving only |
| `POST /sync` | everything `sync` can do: `since inbox wait list looks beat batch` |
| `GET /load?from=&to=` | as `load` |
| `POST /punishments` | one `punish` |
| `POST /punishments/:id/revoke` | `id reason actor actor_name`; with `id steam_id actor_name reason` another server's, on the page |
| `POST /staff`, `DELETE /staff/:steam_id` | one `staff` |
| `POST /servers/:id/revoke` | `id steam_id actor_name window`, on the page |
| `GET /servers` | the servers with their live state |
| `GET /history/:steam_id` | |
| `PATCH /config` | `id steam_id actor_name` and the settings, on the page |
| `POST /remote-sessions`, `DELETE /remote-sessions/:id` | `target_server_id steam_id actor_name` |
| `POST /remote-commands`, `DELETE /remote-commands/:id` | `id session_id action payload`, or `id steam_id actor_name action payload` without a session |
| `POST /remote-commands/:id/ack` | `status message` |

### Pages

`/steam/link`, `/steam/confirm`, `/steam/return` and `/confirm` are the only HTML. They have no scripts, can't be framed, and
keep the signed-in Steam ID in an HttpOnly, SameSite cookie for 12 hours. Game scripts can't read it.

---

## Adding a database

The API never sees SQL. It calls the methods of `Store` in [`src/adapter.ts`](src/adapter.ts), which are things like "revoke
this server and undo its bans", so another database needs three things and no change to the API, the game or the menu:

1. **An adapter**: a class that implements `Store`. [`test/memory.ts`](test/memory.ts) is the shortest complete one.
   [`adapters/sql.ts`](adapters/sql.ts) is the one D1 and SQLite share.
2. **Its migrations**, in a folder of its own beside the adapter, for example `adapters/postgres/migrations/`. Creating and
   upgrading tables is the adapter's job; the API never asks for it.
3. **A name in the self-hosted server's list**: add a line to `ADAPTERS` in
   [`selfhosted/adapters.ts`](selfhosted/adapters.ts) and choose it with `DATABASE=postgres` and `DATABASE_URL`.

Rules that differ between databases and are easy to get wrong:

- **One signing key.** `signingKey` keeps the first key it is given and answers that one ever after, also when two backends start on
  an empty database at the same moment: insert if missing, then read.
- **Atomic.** Methods marked ATOMIC happen entirely or not at all, also against each other. `apply` must check that the
  server is still active inside the same transaction: otherwise a batch on its way could land after its server was revoked
  and rolled back.
- **`seq` becomes visible in order.** SQLite runs one write at a time, so counting up is enough. Postgres and MySQL can
  commit number 8 before number 7, and a reader that saw 8 would never ask for 7. Take the numbers by updating the one
  counter row first in the transaction. Its lock is held until the commit, which puts the commits in order. An
  `AUTO_INCREMENT` or `SERIAL` column alone is not enough.
- **Upserts keep a revoked punishment revoked**, whatever order writes arrive in.
- Booleans, big integers (times don't fit 32 bits) and text comparison (ids are case-sensitive) are the adapter's to map.

Then run the suite against it:

```sh
cd services/network
npm install
npm test                          # the built-in three
ADAPTER=/path/my-adapter.ts npm test   # yours: it exports open(), which answers an empty Store
```

It covers every request over both routes, races between writers, and the order rule. `npm run boundary` fails if anything
in `src/` contains SQL or imports a driver.
