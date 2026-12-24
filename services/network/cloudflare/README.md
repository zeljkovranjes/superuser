# Superuser network on Cloudflare

A Worker with a D1 database. A free Cloudflare account is enough for a community of game servers.

## Set it up

You need [Node.js](https://nodejs.org) 26 or later.

```sh
git clone https://github.com/zeljkovranjes/superuser
cd superuser/services/network
npm install
cd cloudflare
npx wrangler login
npx wrangler d1 create superuser-network     # put the database_id it prints into wrangler.toml
npx wrangler d1 migrations apply DB --remote
npx wrangler deploy
npx wrangler secret put OWNER_STEAM_ID       # your 17-digit Steam ID
npx wrangler secret put PAIRING_SECRET       # openssl rand -hex 32, you type it to link a server
npx wrangler secret put TOKEN_SECRET         # another openssl rand -hex 32, never typed anywhere
```

`deploy` prints the address, like `https://superuser-network.<your-name>.workers.dev`. Enter it in the game under
**Network**. Opening it in a browser says whether anything is still missing.

There is no deploy button: it copies only one folder of the repository, and the API is shared with the self-hosted server in
the folder beside this one.

## Update

```sh
git pull
cd services/network && npm install && cd cloudflare
npx wrangler d1 migrations apply DB --remote
npx wrangler deploy
```

## Free plan

The free plan allows 100,000 requests and 100,000 written database rows a day. The network plans for 80,000 requests:

| Linked servers | Each asks every |
|---|---|
| up to 13 | 15 s |
| 14 | 15.1 s |
| 50 | 54 s |

If 80% of the budget is used before the day ends (midnight UTC) servers ask every 45 s, from 90% every 90 s. An empty server
asks every 2 minutes. While a server waits for its next turn the Worker holds its request for up to 15 seconds and looks every
2 seconds, so with up to 13 servers a ban usually arrives within about 2 seconds.

Asking costs no writes. A linked server writes one row every few minutes; a ban writes about ten.

On the paid plan choose **Cloudflare Paid** in the Network menu under **Sync & Settings**: servers then ask every 5 s and the
budget is yours to set.

## What to know

- Request logs are off in `wrangler.toml`, because the addresses game servers ask for carry bans, names and reasons.
- Changing `PAIRING_SECRET` affects nothing that is linked. Changing `TOKEN_SECRET` unlinks every server.
- To serve it under a path of your own domain, add the variable `PUBLIC_URL` with the whole address.
