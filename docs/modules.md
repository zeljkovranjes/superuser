# Install a Superuser module

Install modules in game, not by copying folders. The [modules directory](../modules) contains sBreen source code. Superuser doesn't scan the server or the Workshop addon for loose `.sbreen` files.

Other Workshop addons can also extend Superuser with C# code. Those aren't installed here: mount the addon on the server, then an owner turns it on in **Modules > Installed**, where it has the mark **External addon**. It is full code that isn't sandboxed and wasn't reviewed by the Registry, so only use authors you trust. To write one, read [Extend Superuser with your own Workshop addon](addon-api.md).

**Asked for a private Registry key?** Update the host. Browsing and installing public releases don't need a key. On a server without a publisher key, choose **Sign in with Steam** in Registry or Studio to publish. Check that the six-digit code matches the one in game and sign in only on `steamcommunity.com`. Superuser remembers that Steam account on this device for up to 30 days. Never share a key or sign in from a link someone sends you.

## If modules are missing

1. On the original server, open **Modules > Installed** or run `/modules`. If a module is listed, check its switch, errors and dependencies before reinstalling. A Registry connection error doesn't remove installed projects.
2. If the list is empty after a move or update, stop the server and [back up the entire `superuser/` data folder](https://sbox.chomnr.com/superuser/data-and-backups/). Check that you're using the original host's data. The installed project index and source live in `superuser/private/sbreen/`, not in a database export.
3. If you have a working backup, restore the matching folder on a test copy first. Don't delete the current folder or overwrite an existing project. Optional modules from older builds may need to be installed separately. Installing source alone won't restore missing saved data.

## Install a release from the Registry

1. Join the server as an owner. Press **Insert** or type `!menu` in chat, then open **Modules > Registry**.
2. Search for the module, for example **Prefixes**. Check the publisher, requirements and permissions under **Trust & Stats**, then choose **Review source**.
3. Choose **Install v…** to keep that version until you update it, or **Subscribe** on the latest release to install it and follow updates. You don't need to do both.
4. Open **Modules > Installed**. Check that the module is on and running. If it isn't, check its status and start any required modules first.

Not every module adds a sidebar page. For example, **Prop Protection** appears in **Settings**. The [module guides](https://sbox.chomnr.com/superuser/modules/) list the controls and dependencies for each module.

### Bulk commands

By default, a bulk command previews its targets without changing anything. In the command bar or admin menu, choose **Use command**, review the prepared line and press Enter. In chat, repeat the command with the eight-character code from the last line within 30 seconds. If the targets or action change, request a new preview.

Owners can enable **Settings > Moderation > Run bulk commands immediately**. To skip confirmation only for a trusted rank, leave the server setting off and add a rank override, e.g. `/set moderation.instant_bulk true --rank owner`. This also applies to kicks and prop cleanup. It does not grant bulk or action permissions, bypass immunity, raise the 32-player limit or allow bulk bans.

## Use source from GitHub

**Studio doesn't require a Registry key.** Test on a private server first. The source on `main` can differ from the published release. Install dependencies first: Prop Protection before Anti Prop Griefing, and Basic Anticheat before Replay System.

1. Pick one folder under [modules](../modules). If that module ID is already installed from the Registry, follow [Edit an installed release](https://sbox.chomnr.com/superuser/developers/studio/#edit-an-installed-release) instead of creating a second copy.
2. As an owner, open **Modules > Studio** and select **+ New Module**. Replace the template in `main.sbreen` with the contents of the folder's `main.sbreen`.
3. Use **+ New File** for every other `.sbreen` file in the same folder. Keep each filename and paste its contents into the matching file. For example, [Prefixes](../modules/prefixes) needs both `main.sbreen` and `commands.sbreen`.
4. Check **Diagnostics**, fix any errors and choose **Save**. The first save installs the project on this server. It doesn't publish it or subscribe it to updates. Check **Modules > Installed** for its status.

Local and Registry copies use separate saved fields and can't share an installed ID. **Save** is enough to use a project locally.

**Publish to Registry** checks the source with the compiler. The first release of each module ID stays private until the Registry owner approves it under **Modules > Registry > Moderation > Submissions**. A game server's Superadmin rank doesn't grant Registry review access. Once approved, compiled updates from the same publisher go live without another review. Released source is public.

To write your own module, start with [your first sBreen command](https://sbox.chomnr.com/superuser/developers/) or try a [complete example](https://sbox.chomnr.com/superuser/developers/examples/).
