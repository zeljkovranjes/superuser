# Services

Small programs that run outside the game and that a Superuser server can talk to. None of them is needed:
subscribing to the Workshop addon is still the whole install.

| Folder | What it is |
|---|---|
| [`permissions/`](permissions/) | Optional dedicated-server sync for Sandbox and addon permissions. |
| [`storage/`](storage/) | Remote storage: the protocol a storage service speaks, for any database. |
| [`storage/cloudflare-d1/`](storage/cloudflare-d1/) | A storage service on Cloudflare Workers and D1, with a deploy button. |
| [`network/`](network/) | Links your servers into one community: shared bans, staff and remote management, on Cloudflare or your own machine. |

## Sandbox permissions

For a dedicated server, start the helper **before starting the server**, as the server user. Give it the engine's
`config/users.json`, the game's `data/facepunch/sandbox/superuser/private/native.json` and a ceiling for each Steam ID.
Use your server's paths. Back up an existing users file first.

```sh
python3 permissions/sync.py config/users.json data/facepunch/sandbox/superuser/private/native.json \
  --allow 76561199000000001=sandbox.noclip,sandbox.physgunplayers \
  --allow 76561199000000002=admin
```

**Sandbox permissions** is on by default. If your server already has it switched off or disables new modules,
enable it under **Modules → Sandbox permissions** or run `/module native on`.
Under **Ranks → Permissions → Sandbox and addons**, grant the matching `native.` keys.
Owners request all keys; no other rank requests them by default.
The helper grants only the intersection with `--allow`. Use `admin` only for people you trust with **all**
Sandbox admin actions, including bans and settings. Existing unmarked users keep their native permissions
and aren't managed. To move someone under rank control, remove their manual entry yourself first.

Keep one helper running per server. It removes managed grants on a normal stop or when requests stop arriving.
After a crash, restart the helper before the game to clear stale entries. If the game started without a users
file, restart it so it can watch that file. A network host check (`IsHost`) always stays host-only.

Cooperating addons can instead call `Superuser.IsAdmin(connection)` or
`Superuser.HasGamePermission(connection, "myaddon.edit")` on the host without installing a helper.
For custom rank grants, declare the permission in Sandbox with `[Permission]` and keep the module enabled.
