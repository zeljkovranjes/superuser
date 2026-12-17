# Services

Small programs that run outside the game and that a Superuser server can talk to. None of them is needed:
subscribing to the Workshop addon is still the whole install.

| Folder | What it is |
|---|---|
| [`storage/`](storage/) | Remote storage: the protocol a storage service speaks, for any database. |
| [`storage/cloudflare-d1/`](storage/cloudflare-d1/) | A storage service on Cloudflare Workers and D1, with a deploy button. |
