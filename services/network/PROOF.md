# Proof

Real runs on 2026-12-24 with two dedicated s&box servers and two clients, `-nosteam`, on one machine together with the backend.
Steam was a stand-in that answers sign-ins like Steam's OpenID. Times are therefore without any distance between servers and backend.
Times of day are those of the logs.

Before the runs the servers were made different: other players, a ban, a rank, a module and a setting that only one of them has.

## Not proven here

- A sign-in at the real steamcommunity.com, with a real account. Only the stand-in was used.
- The live Deploy to Cloudflare button, and a Worker on Cloudflare itself. D1 was `wrangler dev` on the same machine. The folder
  copied out on its own was started with `wrangler dev`, set up its tables and answered a pairing with only the Steam ID and one secret.
- The load of 1,000 and 10,000 punishments with 50 staff, the D1 writes per day, and one hour of somebody looking at a server.
- Cloudflare Paid's intervals in game (the suite checks the rule).
- Giving a network rank in the menu and using it on the other server. The suite covers the backend's side.
- Revoking with a rollback from the menu's window. It was run through `/network revoke`, which that window sends.
- The runs in this file were made before the last change of the backend (looking up actions only among their own names). The suite was
  run after it: 115 tests pass.

## The network

| Check | Result |
|---|---|
| Ban on A until B refuses the player, self-hosted, 20 bans | all arrived, median 200 ms, fastest 87, slowest 291 |
| The same, D1 with the free plan's rules, 20 bans | all arrived, median 1.2 s, fastest 0.2, slowest 2.1 |
| Backend stopped: a ban on A and 200 gags | in force on A at once, "201 waiting to be sent" |
| A restarted while the backend is down | still 201 waiting |
| Backend started again | all 200 gags on B after 28.8 s, nothing left waiting (A asks less often while it can't reach it) |
| B revoked with "last 1 hour" | its 5 punishments undone, its ban gone on A within 6 s, A's own ban kept |
| Revoked with a wrong pairing secret | refused: "The pairing secret is wrong." |
| B after it was revoked | keeps enforcing what it knew. An empty server hears of it at its next check-in, up to a minute later |

The three adapters (memory, SQLite, D1) pass the same suite over both routes. `npm run boundary` finds no SQL and no driver in the API.

## Looking at another server

First view after switching, in seconds:

| | Home | then the player list |
|---|---|---|
| self-hosted, players on both | 0.3 to 0.7 | 0.4 to 0.6 |
| self-hosted, the other server is empty | 15, 27 and 60 | |
| D1, free plan | 1.7, 3.2, 8.2 and 10.1 | 2.3 to 14.3 |

An empty server checks in once a minute (every 2 minutes on Cloudflare), so its panel can stay empty that long. It says so.

| Check | Result |
|---|---|
| 12 views, back and forth: name, players, bans, ranks, modules and a setting compared with the server they belong to | 0 wrong |
| 20 switches within seconds while answers still arrive | ends on the local server with its own data |
| An answer that belongs to another view | dropped, the page shows the right server |
| Another staff member's menu meanwhile | not switched |
| Return to Local Server | 7 ms, no remote frame left |

## Acting on it

Every one of these went through the command queue. The confirmation page was opened and pressed by a script in place of the overlay.

| Action from A's panel on B | Result |
|---|---|
| Kick | one sign-in, then the player was gone |
| Announcement until its result is back, 8 times | median 2.4 s, fastest 0.4, slowest 2.8 |
| Module off and on, read on B itself | running, disabled, running |
| Map to facepunch.construct | B was on Flatgrass, then on facepunch.construct, 70 s with the download. The command survived the change |
| Restart | back and reported after 29 s and 31 s |
| Rank given, setting changed | done after the page, read on B |
| Setting that was changed on B meanwhile | refused, with the value it has now |
| `/goto`, `/bring`, `/spectate` | refused: Local server only |

With `facepunch.flatgrass` the change was refused once with "No matching published map was found", seconds after a restart. The
package does exist, and why the lookup came back empty wasn't found out.

**Offline.** 59 covers and 13 buttons that change something were counted on Players with an open profile, Bans, Ranks, Modules,
Server and Settings:

| | covers closed | buttons that can be pressed |
|---|---|---|
| online | 4 (Spectate, IP ban, Screenshot, Screenshots: never remote) | all |
| B stopped | 59 of 59 | none |
| B back | the same 4 | all |

The panel said "Server Offline - Read-Only Cache" 43 to 46 s after B stopped.

**Security**, with commands made by hand on A:

| Command | Answer |
|---|---|
| control: an allowed `/warn` | done |
| `/storage disconnect`, `/set` | B: can't be used from another server |
| making somebody an owner | B: only on their own server |
| turning Remote management off | B: only on this server |
| an action that doesn't exist | A didn't send it. That the backend refuses it too, also `constructor`, `toString` and `__proto__`: test "refuses actions it doesn't know, also names every object has" |
| a player without a network rank | A didn't send it. The backend's own refusal: tests "ends a session that is idle, old, over its limit, or whose owner lost the rank" and "shows a server's state to those who may look, and asks it for details only meanwhile" |
| a confirmation page that was used | nothing to confirm |
| somebody else's Steam account on the page | refused, the command still waits |
| a server with another menu format | read-only, names the version |

## Confirm local actions with Steam

| | Off | On |
|---|---|---|
| Module switch | at once (65 ms) | waits for the page, module still running, then off |
| Kick, ban, gag, warn on a player who is there | at once | at once (5 to 10 ms) |

With it off and the backend stopped, a module switch and a ban also took effect at once.

## Sandbox and Signal Yard

Signal Yard is a game that isn't based on Sandbox, with the build for other games.

| Check | Result |
|---|---|
| Linked Yard server without a player | connected 10 s after the server started |
| Its panel from Sandbox | after 1.4 s. "This game can't change maps from Superuser", and a map change was refused with that |
| Announcement from Sandbox to the Yard | done |
| Ban on Sandbox until the Yard refuses the player | 1.7 s |
| From the Yard to Sandbox: panel, announcement, module switch | 0.6 s, done, done |
| Script errors in the Yard's log | 0. The module Prop Protection says that this game has no props |

## The server dropdown

| | Dropdown |
|---|---|
| not linked | none, and no gap in the title bar |
| linked, the only server | none |
| a second server links | appears without reopening the menu |
| the second server is revoked while its panel is open | gone, the menu is back on its own server after 0.2 s and says why |
| staff member without `network.remote_view` | none |

## Text on one line

Distance of the middle of the capitals from the middle of the badge, in screen pixels:

| | 1080p | 1440p | 4K |
|---|---|---|---|
| server name | +0.1 | +0.4 | +0.2 |
| map, game, players | -0.5 | +0.5 | +0.3 |
| Last Sync | 0.0 | 0.0 | +0.6 |
| Return to Local Server | -0.5 | +0.3 | **+0.95** |
| name in the Network page's strip | -0.5 | 0.0 | 0.0 |
| `x15` in its button in the logs | +0.5 | +0.3 | +0.6 |

Before: name -1.9, details -1.5, Return -1.5, `x15` and the pills about +1.5 at 1080p. The Return button at 4K is still about one
screen pixel low: text moves in whole pixels, and no single offset was found that is right at all three sizes.
