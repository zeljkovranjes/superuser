# Superuser

<img src="addon/Assets/ui/branding/superuser-mark-readme.svg" alt="Superuser" width="88" align="right">

Superuser is a server administration addon for s&box's [Sandbox](https://sbox.game/facepunch/sandbox). Assign ranks, moderate players, and review staff actions in-game.

- [Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3852182886)
- [Documentation](https://sbox.chomnr.com/superuser/)
- [Install a module or use GitHub source](docs/modules.md)
- [Extend Superuser with your own Workshop addon](docs/addon-api.md)
- [sBreen module examples](https://sbox.chomnr.com/superuser/developers/examples/)
- [Report an issue](https://github.com/zeljkovranjes/superuser/issues)

<details>
<summary>Screenshots</summary>

<p>
  <img src="docs/images/commands.jpg" alt="Commands with argument types and module filters" width="49%">
  <img src="docs/images/ranks.jpg" alt="Editing the Admin rank and its permissions" width="49%">
</p>
<p>
  <img src="docs/images/logs.jpg" alt="Live audit log with action and outcome filters" width="49%">
  <img src="docs/images/studio.jpg" alt="Editing a welcome command in sBreen Studio" width="49%">
</p>

With optional sBreen modules installed:

<p>
  <img src="docs/images/modules.jpg" alt="Installed modules and their on/off switches" width="49%">
  <img src="docs/images/basic-anticheat.jpg" alt="Basic Anticheat checks and thresholds" width="49%">
</p>
<p>
  <img src="docs/images/prefixes.jpg" alt="Rank prefixes with chat and scoreboard previews" width="49%">
  <img src="docs/images/weapon-editor.jpg" alt="Weapon Editor showing M4A1 damage and ballistics" width="49%">
</p>

</details>

<details>
<summary>Remote storage (Cloudflare D1 or your own database)</summary>

Superuser saves ranks, bans, players and settings in a file on the game server. Remote storage keeps a live copy
in a database you run, so a lost disk or a new machine does not lose them. The game server keeps working from its
own file; logs, screenshots and backups stay on it.

**With Cloudflare D1** (free plan is enough for one server):

[![Deploy to Cloudflare](https://deploy.workers.cloudflare.com/button)](https://deploy.workers.cloudflare.com/?url=https://github.com/zeljkovranjes/superuser/tree/main/services/storage/cloudflare-d1)

1. In game, open the Superuser menu, go to **Storage** and press **Generate key**. Copy the key.
2. Click the button above, sign in to Cloudflare and paste the key into the `ACCESS_KEY` field.
3. When it finishes, copy the address it gives you (`https://….workers.dev`).
4. Back in **Storage**, paste the address and press Connect.

An empty database is filled from your server straight away. To move to a new machine, connect it to the same
database and choose Restore.

**With your own database:** run any small web service that speaks the
[storage protocol](services/storage/README.md). The Cloudflare example in
[`services/storage/cloudflare-d1`](services/storage/cloudflare-d1) is a working reference.

The access key is saved only on the game server and is never sent to players. Anyone who has it, or who can open
your database, can read and change your ranks and bans, so treat it like a password.

</details>

## License

You can use, modify, and share Superuser for free. You may not sell it or modified copies. See [LICENSE](LICENSE).

[Twemoji graphics](https://github.com/twitter/twemoji/tree/v14.0.2) © 2019 Twitter, Inc and other contributors are licensed separately under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). The chat icons are packed into a single image.
