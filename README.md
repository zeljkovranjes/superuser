# Superuser

<img src="addon/Assets/ui/branding/superuser-mark-readme.svg" alt="Superuser" width="88" align="right">

Superuser is a server administration addon for s&box's [Sandbox](https://sbox.game/facepunch/sandbox). Assign ranks, moderate players, and review staff actions in-game.

- [Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3852182886)
- [Documentation](https://sbox.chomnr.com/superuser/)
- [Module examples](docs/modules.md)
- [Report an issue](https://github.com/zeljkovranjes/superuser/issues)

<details>
<summary>Screenshots</summary>

<p>
  <img src="docs/images/command-bar.jpg" alt="The command bar with the ban form and an Undo toast" width="49%">
  <img src="docs/images/ranks.jpg" alt="The Ranks section with a rank's permissions" width="49%">
</p>
<p>
  <img src="docs/images/logs.jpg" alt="The audit log" width="49%">
  <img src="docs/images/prefixes.jpg" alt="The prefix editor" width="49%">
</p>
<img src="docs/images/canticheat.jpg" alt="The CAnticheat section with its checks" width="49%">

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
