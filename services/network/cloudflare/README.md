# Superuser network on Cloudflare

A Worker with a D1 database. A free Cloudflare account is enough for a community of game servers.

[![Deploy to Cloudflare](https://deploy.workers.cloudflare.com/button)](https://deploy.workers.cloudflare.com/?url=https://github.com/zeljkovranjes/superuser/tree/main/services/network/cloudflare)

## Set it up

1. **Deploy.** Press the button and sign in to Cloudflare. Enter two things:
   - `OWNER_STEAM_ID`: your 17-digit Steam ID. Only this Steam account can link servers.
   - `PAIRING_SECRET`: a password you make up, 16 to 128 characters. Use a long random one from a password manager. You type
     it in the game to link a server, so keep it.

   The other fields can stay as they are. Cloudflare copies this folder into a new repository in your GitHub or GitLab
   account, creates the database and deploys the Worker.
2. **Copy the address.** Open the Worker in the Cloudflare dashboard (**Workers & Pages**, **superuser-network**) and copy its
   address, like `https://superuser-network.<your-name>.workers.dev`. Opening it in a browser says whether anything is missing.
3. **Link your server.** In game, open the Superuser menu, then **Network**, and enter the address and the pairing secret.

### By hand

You need [Node.js](https://nodejs.org).

```sh
git clone https://github.com/zeljkovranjes/superuser
cd superuser/services/network/cloudflare
npm install
npx wrangler login
npx wrangler d1 create superuser-network     # put the database_id it prints into wrangler.toml
npm run deploy                               # the tables, then the Worker
npx wrangler secret put OWNER_STEAM_ID
npx wrangler secret put PAIRING_SECRET
```

## Update

Copy the newer `worker.js` and the files in `migrations/` from this folder into your repository. Cloudflare deploys it again. By
hand: `git pull`, then `npm run deploy`.

## Changing a secret

- `PAIRING_SECRET`: the keys of your servers are made from it, so changing it **unlinks every server**. Link them again with the
  new one. The network's bans and staff stay.
- To be able to change it later without that, add the secret `TOKEN_SECRET` (32 characters or more, from `openssl rand -hex 32`)
  **before you link the first server**. The keys are made from it then, and you never type it anywhere. Changing
  `TOKEN_SECRET`, or adding it later, unlinks every server.
- If you lose the pairing secret, set a new one in the Worker's settings and link your servers again.
- The database holds no secret. But somebody who has both a copy of the database and a guessable pairing secret could make a
  server's key, which is why it should be long and random.

## Free plan

The free plan allows 100,000 requests and 100,000 written database rows a day. The network plans for 80,000 requests:

| Linked servers | Each asks every |
|---|---|
| up to 13 | 15 s |
| 14 | 15.1 s |
| 50 | 54 s |

If 80% of the budget is used before the day ends (midnight UTC) servers ask every 45 s, from 90% every 90 s. An empty server
asks every 2 minutes, unless someone looks at it from another server. While a server waits for its next turn the Worker holds its
request for up to 15 seconds and looks every 2 seconds, so with up to 13 servers a ban usually arrives within about 2 seconds.

Asking costs no writes. A linked server writes one row every few minutes; a ban writes about ten.

On the paid plan choose **Cloudflare Paid** in the Network menu under **Sync & Settings**: servers then ask every 5 s and the
budget is yours to set.

## What to know

- Request logs are off in `wrangler.toml`, because the addresses game servers ask for carry bans, names and reasons.
- `worker.js` is made from the shared source beside this folder. Don't edit it: change `worker/`, `src/` or `adapters/` in
  [`services/network`](..) and run `npm run bundle` there.
- To serve it under a path of your own domain, add the variable `PUBLIC_URL` with the whole address.
