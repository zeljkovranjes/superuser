# Superuser storage on Cloudflare D1

This keeps a live copy of your game server's Superuser records (ranks, bans, players, settings) in a Cloudflare D1
database. A free Cloudflare account is enough.

[![Deploy to Cloudflare](https://deploy.workers.cloudflare.com/button)](https://deploy.workers.cloudflare.com/?url=https://github.com/zeljkovranjes/superuser/tree/main/services/storage/cloudflare-d1)

## Set it up

1. **Get an access key.** In game, open the Superuser menu, then **Storage**, and press **Generate key**. Copy the
   key. You can also make your own: any random text of 32 to 128 letters, digits and - . _ ~ + / =, for example from
   `openssl rand -hex 32`.
2. **Deploy.** Press the button above and sign in to Cloudflare. Paste the key into the `ACCESS_KEY` field. The
   other fields can stay as they are. Cloudflare copies this folder into a new repository in your GitHub or GitLab
   account, creates the database and deploys the service.
3. **Copy the address.** When the deploy is done, open the Worker in the Cloudflare dashboard (**Workers & Pages**,
   **superuser-storage**) and copy its address. It looks like `https://superuser-storage.<your-name>.workers.dev`.
   Opening it in a browser shows a short page that says whether an access key is set.
4. **Connect.** Paste the address into the Storage page in game and press **Connect**. Other ways:
   - From the server console: `storage connect <address> <access key>`.
   - Without typing the key anywhere: create the file `superuser/private/remote.txt` in the server's data folder,
     with the address on the first line and the key on the second. Superuser reads it when the server starts,
     connects, and deletes the file.

## What is stored

Stored in your database:

- Each record Superuser mirrors: its path (for example `superuser/records/ranks.a.json`) and its text.
- Which game server may write to the database, the number of the last change, and whether the last full upload
  finished.

Not stored:

- The access key. It is a secret in the Worker's settings.
- Audit logs, screenshots, exports and daily backups. They stay on the game server.
- Superuser's private files on the game server, including the address and key you entered there.
- Records larger than 1,000,000 bytes. Superuser skips them and tells you.

## What to know

- **Who can read and change your records.** Whoever has the access key. Also anyone who can open your Cloudflare
  account or read the D1 database. A restore loads whatever the database holds, so a restore is only as safe as
  that account.
- **Records travel in web addresses.** The addresses the game server asks for carry pieces of your records. When a
  request fails, the full address appears in the game server's own console. If you turn on request logs in
  Cloudflare, the addresses are kept there too (see below).
- **Use one key per database.** Do not reuse a key for a second service.
- **Anyone can send requests to the address.** Without the key they get nothing. But on the free plan they could use
  up the day's 100,000 requests. Syncing then pauses until the next day; the game server keeps working and sends
  the changes later. If that worries you, put the service on a domain of your own with a firewall rule that only
  lets the game server's IP address through.

## Free plan limits

On the Workers Free plan a Worker gets 100,000 requests a day and 10 ms of CPU time per request, and D1 gets 5 million
rows read and 100,000 rows written a day, 500 MB per database and 5 GB in total
([Workers limits](https://developers.cloudflare.com/workers/platform/limits/),
[D1 pricing](https://developers.cloudflare.com/d1/platform/pricing/),
[D1 limits](https://developers.cloudflare.com/d1/platform/limits/)). Superuser sends changes in batches, so a busy
server uses a small part of this. A new record costs about 2 rows written, a changed or deleted record about 1, and
each time a game server starts it reads every record once to count them. If you go over a limit, the service refuses
requests until the next day; the game server keeps working and sends the changes later.

## Change the access key

1. Make a new key (Generate key in the Storage page, or `openssl rand -hex 32`).
2. In the Cloudflare dashboard, open **Workers & Pages**, **superuser-storage**, **Settings**, **Variables and
   Secrets**, and change the `ACCESS_KEY` secret to the new key. From a terminal: `npx wrangler secret put ACCESS_KEY`.
3. In game, disconnect on the Storage page and connect again with the same address and the new key.

The old key stops working as soon as the secret is saved. Your records are kept, and the game server is recognised
as the one that writes to the database.

## Delete everything

1. In game, open **Storage** and disconnect, so the game server stops sending.
2. In the Cloudflare dashboard, open **Workers & Pages**, **superuser-storage**, **Settings**, and delete the Worker.
3. Open **Storage & Databases**, **D1**, **superuser-storage**, **Settings**, and delete the database. This deletes
   every record for good.
4. If you no longer want it, delete the repository Cloudflare created in your GitHub or GitLab account.

## Deploy by hand (instead of the button)

You need Node.js 22 or later and a Cloudflare account.

```sh
npm install
npx wrangler login
npx wrangler d1 create superuser-storage
```

Put the `database_id` it prints into `wrangler.jsonc`, then:

```sh
npm run deploy
npx wrangler secret put ACCESS_KEY
```

`deploy` first creates the tables in the database, then uploads the service. `wrangler secret put` asks for the key;
paste it there. Then continue at step 3 above.

## Request logs

Request logging is off (`observability` in `wrangler.jsonc`). The addresses the game server asks for carry pieces
of your records, and with logging on Cloudflare would keep them for a few days. Turn it on only while you look
into a problem.

## Your own domain (optional)

The service works at any address that reaches the Worker, also under a path of your own domain, for example
`https://example.com/storage`. Superuser then uses that whole address. To see the start page at that path as well,
add a variable `PREFIX` with the path (here `/storage`).

## Local development

You need Node.js 22 or later.

```sh
npm install
npm run dev:game
```

`dev:game` prepares a local database and serves the service at `http://localhost:8080` with the access key
`superuser-dev-access-key-000000000001`. Connect a local game server with
`storage connect http://localhost:8080 superuser-dev-access-key-000000000001`. It uses port 8080 because s&box only
lets scripts reach `localhost` on ports 80, 443, 8080 and 8443. Nothing leaves your machine, and no Cloudflare login
is needed.

`npm run dev` serves on `http://localhost:8787` with the key from a `.dev.vars` file: copy `.dev.vars.example` to
`.dev.vars` and fill in a key of at least 32 characters.

Checks:

- `npm run check` checks the types.
- `npm test` runs the tests against a local database.
- `node test/conformance.mjs <address>` runs the whole protocol against any storage service, with one line per
  check. It reads the key from the environment variable `SUPERUSER_STORAGE_KEY`, or from a second argument.
  **It deletes every record in the database behind that address.** Only point it at a test database.

The protocol itself is described in [`../README.md`](../README.md).
