# Proof

Real runs on 2026-12-24 with two dedicated s&box servers and two clients, `-nosteam`, on one machine together with the backend.
Steam was a stand-in that answers sign-ins like Steam's OpenID. Times are therefore without any distance between servers and backend.
Times of day are those of the logs.

Before the runs the servers were made different: other players, a ban, a rank, a module and a setting that only one of them has.

## Not proven here

- A sign-in at the real steamcommunity.com, with a real account. Only the stand-in was used.
- The live Deploy to Cloudflare button, and a Worker on Cloudflare itself. D1 was `wrangler dev` on the same machine. The folder
  copied out on its own was started with `wrangler dev`, set up its tables and answered a pairing with only the Steam ID and one secret.
- Cloudflare Paid's intervals in game (the suite checks the rule).
- An IP ban by a player's real public address: everybody on one machine joins from the same local one. `/banip` was compared with an
  address written into the player's record by hand.
- Map change, restart and rank change under "Acting on it" were made before the last changes to who may confirm what. The simple actions and
  the network owner's list were run again after them, see "Once more on 0.1.25".

## Who may do what

The pairing secret starts a link and does nothing else. The backend signs with its own random key.

| Check | Result |
|---|---|
| Both servers linked to a backend without `TOKEN_SECRET`, and the backend started again | they go on without linking again |
| Undo a punishment, change the main server (there and back), and revoke with "Last 1 Hour" pressed, each in its window in the menu | nothing changed before the page was confirmed, then done within a second |
| The page for the undo | the player, what it was given for, on which server and by whom |
| The page for the main server | the old and the new one by name |
| The page for the revoke | the server, the last hour, and how many punishments it undoes: 2 |
| After that revoke | the ban and the gag of the last hour are gone, a ban made two hours before stays, the server is out |
| Another Steam account on that page | refused, the server stays linked |
| The same page again | nothing to confirm |
| Everything somebody with the pairing secret and a linked server's key can send for the owner | nothing changes. In the suite, on all three adapters and both routes |

### Ranks from the main server

| Check | Result |
|---|---|
| Rank given under Network Staff on A, a rank with the same id exists on B | B asks its owner. Until then the player can't use it there |
| "Use It" pressed on B | the player can ban on B |
| Without `network.ban_global` | their ban stays on B |
| With it, granted on A only | counts everywhere, on A after 0.9 s |
| Limited to B in the menu | gone on A after 0.5 s, still works on B |
| "Remove Everywhere" while the player is on B | gone there after 0.6 s |
| `/rank <id> Owner` from A, confirmed on the page | refused by B |
| A rank change for B's owner, by nickname | refused by B |
| "Add note" on another server's player | off, no note field. `/note` by hand is refused, and its text is nowhere in the log, the commands or the messages |

## The network

| Check | Result |
|---|---|
| Ban on A until B refuses the player, self-hosted, 20 bans | all arrived, median 200 ms, fastest 87, slowest 291 |
| The same, D1 with the free plan's rules, 20 bans | all arrived, median 1.2 s, fastest 0.2, slowest 2.1 |
| Backend stopped: a ban on A and 200 gags | in force on A at once, "201 waiting to be sent" |
| A restarted while the backend is down | still 201 waiting |
| Backend started again | all 200 gags on B after 28.8 s, nothing left waiting (A asks less often while it can't reach it) |
| B after it was revoked | keeps enforcing what it knew. An empty server hears of it at its next check-in, up to a minute later |

The three adapters (memory, SQLite, D1) pass the same suite over both routes. `npm run boundary` finds no SQL and no driver in the API.

### Many punishments

10,021 punishments in force and 50 staff, self-hosted.

| Check | Rows | Result |
|---|---|---|
| Linking a server, from opening the confirmation page to everything in force | 10,021 | 4.3 s, saved to disk 3.4 s later. Worst frame 42 ms |
| Starting from the local copy | 10,021 | 65 steps, one a frame: 0.3 s in all, worst step 13.5 ms |
| Ban on A until B refuses the player, 20 bans | 10,021 | all arrived, median 249 ms, slowest 322 |
| 10,000 punishments arriving at once on a server in use | 10,021 | in force after 6 s, saved after 10 s, the server stays in play |
| Frames over 50 ms meanwhile, 9 recordings | 10,021 | 0 to 11 of about 1,500. Most fall on saving the copy to a disk that was 99% full |
| Network bans, one page, list open | 10,021 | 1 ms, 8 to 24 ms when it is worked out for the first time |
| The server's own Bans page | 8,521 | 3 to 5 ms, 21 ms for the last page |

Single frames of 288 to 635 ms showed up in 4 of 15 recordings, not in the last six, which were made to find them. In those
the collector never paused, and the longest frame was 75 ms. The same long frames ("Mostly game code", 238 to 381 ms) were logged on
servers without a network, with 0.1.24 too, so they aren't put down to the network. What causes them wasn't found.

### Rows written in D1

Free plan rules, two servers with one player each, counted for ten minutes by D1 itself:

| | Rows written | A day at that rate | Requests a day |
|---|---|---|---|
| nobody looks at another server | 9 | 1,300 | 11,520 |
| one staff member has the other server's full panel open | 88 | 12,700 | 11,520 |

The free plan has 100,000 of each.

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

Add note was closed to other servers after this count: with it 5 buttons are never remote.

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

### Once more on 0.1.25

Two Sandbox servers and a third one played by the test client, self-hosted. Everything from A's panel, read on B itself.

| Check | Result |
|---|---|
| Announcement | on the screen of the player on B |
| Kick a player who is there | gone, and can join again |
| Ban them, then unban | in force and gone, then not in force and back on B |
| Module off and on | disabled, running |
| A setting from 10 to 7 and back, typed as a command | 7, then 10 |
| The network owner's list with a setting change that waits for its page | "Change 1 setting." and the server. No value, neither in the menu nor in what a third server gets when it names the owner |
| Cancel in that list | cancelled within a second, the setting stays, the page has nothing to confirm |
| End in the list on A, for a session from A to B | ended within a second, without a page |
| End in the list on A, for a session between B and the third server | ends only after the page, which names the person and both servers. Another Steam account can't confirm it |
| The third server ends the session from A to B with the plain request | refused. Through the page it works |
| Leaving the panel | the session has ended within a second |

Two bugs came up. Both are fixed, and what they touch was run again:

- A setting typed in another server's panel was refused as "changed meanwhile" unless Settings had been open. Its value is read first now. The
  settings under Modules and Ranks were empty for the same reason: all 61 are there now.
- Cancel was offered for commands between two other servers, where it did nothing. It is shown only where it works. Ending their session
  cancels such a command too.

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

## Superuser without a network

0.1.24 on one server and this version on the other, neither linked, the same script against both and the answers compared.

| Check | Result |
|---|---|
| 420 answers: 93 commands each as owner, admin, moderator and player, and 48 more in use on a player who is there | equal, but for `/help`, and for file names and seconds that differ from run to run |
| Commands offered | the owner has four more: `/announce`, `/changemap`, `/restartserver` and `/network`. Admin, moderator and player: the same |
| Temporary rank for a minute | runs out on both, back to player |
| Ban a player who is there, let them try again, restart, try again, unban, kick | equal: out, kept out, kept out, back in, out |
| `/banip` with a public address in the player's record | done, equal |
| Prop Protection, Prefixes and a module with a setting, commands and saved data | equal, also what they saved after a restart |
| Chat, chat while gagged, chat after `/ungag` | arrives, doesn't arrive, arrives. The same on both |
| Remote storage: connect, upload, a ban, disconnect | equal, the ban is in the remote database |
| The Registry's list and `/version` | equal |
| Those three with a linked network on the same server | work, and a ban of the other server arrives meanwhile |
| Signal Yard, not based on Sandbox: 15 commands, a kick, and a ban that keeps the player out | equal, no script errors |

**Upgrade and back.** Bans, an IP ban, gags, warnings, notes, a custom rank with permissions, a temporary rank, changed settings and modules
were made on 0.1.24, and this version started on a copy.

| Check | Result |
|---|---|
| 38 punishments and notes, every rank with its permissions, who holds what, 96 settings, 7 answers about them | equal |
| The audit log of 0.1.24, 263 lines | reads the same |
| The saved files after a minute without a player | no document changed |
| 0.1.24 started again on what this version wrote, with a new ban, a rank that holds the new permissions and a network setting | loads without a warning, all of it equal, and it goes on working |

**The menu** at 1080p, every section, a player's drawer, the ban window, the command bar, the palette and a popped-out window side by
side. What differs is meant to:

- two more sections in the list on the left, Server and Network
- Change map and Announce among the quick actions on Home
- a Network category in Settings

There is no dropdown, no frame, and no scope choice in the ban window.

**Cost** of one player on an idle server, 30 seconds each, four times in turn:

| | 0.1.24 | this version |
|---|---|---|
| average frame | 8.32 to 8.60 ms | 8.29 to 8.49 ms |
| one update of Superuser on the server, median | 0.53 to 0.57 ms | 0.59 to 0.66 ms |
| warnings in the log | performance notices only | performance notices only |

**The package.** `addon/dev/check-publish.sh` with this version open in the s&box editor on the test machine: "Publish preview matches all
1514 files (15711997 bytes)", none missing, twice or empty. No script changed its folder since 0.1.24.
