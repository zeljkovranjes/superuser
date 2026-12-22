# Superuser remote storage

Superuser keeps a server's ranks, bans, players and settings in a database file on the game server (`store.db`).
Remote storage keeps a second, live copy of those records in a database you run: Cloudflare D1 with the example in
[`cloudflare-d1/`](cloudflare-d1/), or anything else behind a small web service that speaks the protocol below.

What it gives you:

- Your data survives losing the game server's disk: connect a new server to the same database and restore.
- You choose where the data lives.

What stays the same:

- The game server always works from its own `store.db`. If the remote service is down, nothing in game changes;
  the changes are sent when it is back.
- Audit logs, screenshots, exports and daily backups stay on the game server. They are not sent.
- One game server writes to one database. A second server connecting to it must restore from it or replace it.

What to know before you use it:

- The records are as safe as the place you put them. Whoever has the access key, runs the storage service or can
  open its database can read every record and change it, and a restore loads whatever is there.
- Requests are web addresses and they carry pieces of the records. When a request fails, the game server's own
  console shows its address. A service or proxy that logs addresses keeps those pieces too.
- Use one access key per database.

## Backups and older versions

Use **Storage → Backup** for a single up-to-date database file. If copying the data folder after a crash,
keep `store.db`, `store.db.bak` and `store.db.log` together. Older Superuser versions ignore the log and
see only the last checkpoint, so recent changes (including bans and removals) can be missing. Restart on
the current version first, then run `storage flush` or shut down cleanly before downgrading. Never run
two servers from the same data folder or put a database backup next to an unrelated log.
If `store.db.claiming` exists, keep it beside the matching database and log. It prevents an
interrupted ownership claim from granting access. If another version changed the saved journal
in the meantime, Superuser puts the old pending commands in `superuser/damaged/journal/`
instead of applying them over the newer changes.
On a healthy sharded server, command changes are written within one second and other data within ten.
A claim waits for its write before granting ownership. If a write fails, other changes stay in force
in memory and Superuser retries. The game cannot force writes to physical disk, so a power loss or
a crash before the next save can still lose changes.

Superuser 0.1.16 reads each module version’s own key/value and ledger files. Later versions
share one working copy across releases of the same module. Before another release changes
key/value data, Superuser saves the previous writer’s values in its version file for
`kv.previous`. Reading an old file does not change it. Ledger pages have no version snapshots.
Going back to 0.1.16 can therefore show older values or no values for a new release. Changes
made in 0.1.16 do not replace a newer shared copy when you upgrade again. Back up the database
before switching versions and keep both backups if you need to reconcile changes.

If the log belongs to a different database, Superuser keeps it as `store.db.log.<id>.orphan` and
opens the database without applying those changes. A damaged copy replaced during recovery is kept
as `store.db.damaged`. Save these files with the rest of the folder before attempting repairs.

## Setting it up in game

1. Make an access key (the **Generate key** button on the Storage page, or 32 to 128 random letters and digits) and
   run a storage service with it (for Cloudflare D1: the deploy button in [`cloudflare-d1/`](cloudflare-d1/)).
2. Give the service's address and the key to Superuser, one of two ways:
   - In game: the Superuser menu, **Storage**. The key is hidden as you type.
   - Without typing it in game: create the text file `superuser/private/remote.txt` in the server's data folder,
     the address on the first line and the access key on the second. Superuser reads it when the server starts,
     connects, and deletes the file.
3. An empty database is filled from the server straight away. A database that already holds records asks whether
   to restore them onto this server or replace them.

The access key is saved only on the game server, in `superuser/private/remote.cfg`. It is never sent to players,
written to the audit log or shown again. Whoever has the key can read and change the server's ranks and bans:
treat it like a password.

The access key is 32 to 128 letters, digits and `- . _ ~ + / =`. The Storage page has a **Generate key** button
that makes a random one; you give the same key to your storage service when you set it up. Never type it in chat.

## Addresses the game can reach

Scripts in s&box can only fetch pictures, so a request is a web address and the answer is a PNG picture whose
pixels carry the reply. The engine decides which addresses may be fetched:

- `https://` to a host name that resolves to a public address: allowed.
- `http://localhost` on port 80, 443, 8080 or 8443: allowed (a service on the same machine as the game server).
- An IP address instead of a name, or a name that resolves to a private network: refused, unless the server is
  started with `-allowlocalhttp`.

Superuser itself accepts only `https://<host name>` and `http://localhost`.

## Protocol (version 1)

Everything is a `GET`:

```
{address}/v1/{request}?{parameters}&n={nonce}&t={time}&sig={signature}
```

- `{address}` is what the owner entered, e.g. `https://storage.example.workers.dev` (a path prefix is allowed).
- Every parameter value uses only `A-Z a-z 0-9 - _`. Text travels as base64url of its UTF-8, without padding.
- `n` is 32 random hex digits. It makes each address unique; the engine caches an address for ten minutes.
- `t` is the time in milliseconds since 1970 (UTC). A service refuses a request more than five minutes off its
  own clock (`clock`).
- `sig` comes last. It is the lowercase hex HMAC-SHA256 of the text `{request}?{everything between "?" and "&sig="}`
  exactly as sent, keyed with the UTF-8 bytes of the access key. For `session/init` the signed text starts
  `session/init?w=`.

A service must compare signatures in constant time and must check the signature before it touches the database.

The signature proves the request came from a holder of the key and was not altered. It does not hide the request:
the parameters, including record text, travel as plain base64url inside the address.

### Answers

Every answer to a known request is HTTP 200 with `content-type: image/png` and `cache-control: no-store`,
refusals included, because a failed download gives the game nothing to read.

The picture is 8-bit RGBA, exactly 256 pixels wide, alpha 255. Reading the red, green and blue of each pixel in
order, left to right and top to bottom, gives bytes: a 4-byte big-endian length, then that many bytes of UTF-8
JSON, then zeros to the end of the last row. An answer holds at most 2,097,152 bytes of JSON.

Success is `{"ok":true, ...}`. A refusal is `{"ok":false,"code":"...","error":"A sentence for the server owner."}`:

| code | meaning |
|---|---|
| `setup` | The service has no access key, or not one of 32 to 128 allowed characters. |
| `auth` | The signature is wrong (usually the wrong access key). |
| `clock` | `t` is more than five minutes from the service's clock, or `u` is more than five minutes ahead of it. |
| `bad` | A parameter is missing or malformed. |
| `writer` | Another server writes to this database. The answer carries `"writer"`. |
| `seq` | The change number is not newer than the last one applied. The answer carries `"seq"`. |
| `pieces` | The last piece of an upload arrived while earlier pieces were missing. Send the batch again. |
| `size` | A record is larger than 1,000,000 bytes or would not fit one answer, or an upload has too many pieces. |
| `busy` | Try again later. |

### State a service keeps

- **Records**: a path (text, up to 512 characters) and a body (text, up to 1,000,000 bytes of UTF-8), neither
  holding the character U+0000. A service refuses a record that it could not send back in one answer (its
  `["path","body"]` JSON over 2,000,000 bytes).
- **writer**: the id (32 hex digits) of the server allowed to write, or empty. It guards against two servers
  writing by accident; it is not a secret.
- **seq**: the number of the last change applied. Every change carries a number `u`, by convention the time in
  milliseconds, and is refused unless `u` is greater than `seq` and no more than five minutes ahead of the
  service's clock. A change that was applied can therefore not be applied again. A captured change that never
  arrived can still be delivered for five minutes, and a captured read can be repeated for five minutes: the only
  place such addresses appear is the game server's own console.
- **complete**: false while a full upload is under way. A database that is not complete must not be restored from.
- **Pieces** of the upload in progress.

### `session/init`

The first request of a session, sent when the server starts and when an owner connects. Changes nothing.

Parameters: `w` (this server's id).

```json
{"ok":true,"v":1,"service":"Cloudflare D1","records":343,"bytes":1331491,
 "writer":"0f3c...","seq":1797500000123,"complete":true,"now":1797500012345}
```

`service` is a short name shown to the owner. `records` and `bytes` are the count of records and the total UTF-8
bytes of their bodies. `now` is the service's clock in milliseconds.

### `session/claim`

Makes this server the writer. A change: carries `u`.

Parameters: `w`, `u`, `mode`:

- `mode=take`: this server becomes the writer. Records are untouched.
- `mode=reset`: this server becomes the writer, every record and piece is deleted and `complete` becomes false.
  Sent before a full upload.

Sets `seq` to `u`. Answers like `session/init`.

### `records/push`

Sends one piece of a batch of changes. A batch is the JSON

```json
{"put":[["path","body"], ...],"del":["path", ...],"complete":true}
```

(`complete` only on the last batch of a full upload), as base64url, cut into pieces of at most 6,000 characters.

Parameters: `w`, `u` (the batch's number, the same on every piece), `i` (this piece, from 0), `c` (how many
pieces, 1 to 400), `d` (the piece).

- Refused with `writer` unless `w` is the writer, and with `seq` unless `u` is greater than `seq`.
- Pieces before the last may arrive in any order and more than once. The server sends the last piece
  (`i = c - 1`) only after every other piece was acknowledged.
- When the last piece arrives the service joins the pieces, applies every put and delete as one transaction,
  sets `seq` to `u` and drops the pieces. Pieces of an older, unfinished batch are dropped.

Answers `{"ok":true,"done":false}` for a stored piece and `{"ok":true,"done":true,"seq":u}` for an applied batch.

### `records/pull`

Reads records in path order, for a restore. Changes nothing; any holder of the key may read.

Parameters: `w`, `a` (base64url of the path to continue after; empty to start).

```json
{"ok":true,"complete":true,"seq":1797500000123,"records":[["path","body"], ...],"next":"c3VwZXJ1c2VyL..."}
```

A page holds about 200,000 bytes of records, and always at least one record. `next` is the value for `a` of the
following request, or `""` when there are no more. `seq` is the database's seq when the page was read: a server
restoring claims the database first (`mode=take`), then pulls, and starts over if `seq` differs from the claim's.

## Writing your own service

Implement the four requests over any database with a table of `path` and `body`. Keep `writer`, `seq` and
`complete` next to it, apply each batch in one transaction, and answer in pictures as described.
[`cloudflare-d1/src`](cloudflare-d1/src) is a small working reference, and
`node cloudflare-d1/test/conformance.mjs <address> <access key>` runs the whole protocol against any service.
It deletes every record in the database it is pointed at, so use a test database.
