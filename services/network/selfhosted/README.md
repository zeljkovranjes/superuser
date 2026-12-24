# Superuser network, self-hosted

A small server with a SQLite file. It needs about 80 MB of memory and answers in a few milliseconds, so servers on this
backend hear of a ban in well under a second.

## Docker

```sh
git clone https://github.com/zeljkovranjes/superuser
cd superuser/services/network/selfhosted
cp .env.example .env        # fill in the values
docker compose up -d --build
```

With Podman: `podman-compose -f podman-compose.yml up -d --build`.

Without a container: Node.js 26 or later, then `node --env-file=.env server.ts`. Set `DATABASE_URL` to a file you want to
keep. Nothing has to be installed.

## An address with https

The game only talks to `https://` host names (and `http://localhost`, see [the overview](../README.md#addresses-the-game-can-reach)).
Point a domain at the machine and put a web server in front. Caddy gets the certificate by itself:

```
network.example.com {
	reverse_proxy 127.0.0.1:8080
}
```

Nginx, inside a `server` block that already has a certificate:

```nginx
location / {
    proxy_pass http://127.0.0.1:8080;
    proxy_read_timeout 30s;
    # Requests are long addresses that carry bans, names and reasons: allow them, and don't log them
    large_client_header_buffers 4 16k;
    access_log off;
}
```

Requests stay open for up to 15 seconds while a server waits for news, so don't set shorter time limits. Set `PUBLIC_URL` to
the same address, then enter it in the game under **Network**.

## The game server is on the same machine

Use `PUBLIC_URL=http://localhost:8080` and turn on **Allow Local/LAN Network Host** in the Network menu. The browser that
signs in with Steam must run on that machine too, because the page is at the same address.

## Backups

The database is `/data/network.db` in the volume `network-data`. Copy it with SQLite's own backup while the server runs:

```sh
docker compose exec network node -e "new (require('node:sqlite').DatabaseSync)('/data/network.db').exec(\"VACUUM INTO '/data/backup.db'\")"
docker compose cp network:/data/backup.db .
```

Keep the copy as private as a password. Besides bans, names, reasons and staff it holds the key that signs for your servers and for
your sign-in, so restoring it brings the linked servers back too.

To keep that key out of the database, set `TOKEN_SECRET` in `.env` before you link the first server, and keep a copy of it somewhere
else: adding, changing or losing it later unlinks every server. `PAIRING_SECRET` can be changed at any time; linked servers stay linked.

## Another database

Set `DATABASE` and `DATABASE_URL` once an adapter exists for it: [Adding a database](../README.md#adding-a-database).
