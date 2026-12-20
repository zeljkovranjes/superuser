# Install a Superuser module

Install modules in game, not by copying folders. The [modules directory](../modules) contains sBreen source code. Superuser doesn't scan the server or the Workshop addon for loose `.sbreen` files or `.csx` modules.

## Install a release from the Registry

1. Join the server as an owner. Press **Insert** or type `!menu` in chat, then open **Modules > Registry**.
2. Search for the module, for example **Prefixes**. Check the publisher, requirements and permissions under **Trust & Stats**, then choose **Review source**.
3. Choose **Install v…** to keep that version until you update it, or **Subscribe** on the latest release to install it and follow updates. You don't need to do both.
4. Open **Modules > Installed**. Check that the module is on and running. If it isn't, check its status and start any required modules first.

Not every module adds a sidebar page. For example, **Prop Protection** appears in **Settings**. The [module guides](https://sbox.chomnr.com/superuser/modules/) list the controls and dependencies for each module.

## Use source from GitHub

Use **Studio** if you want to change a module or try one that isn't listed. Test on a private server first. The source on `main` can differ from the published release.

1. Pick one folder under [modules](../modules). If that module ID is already installed from the Registry, follow [Edit an installed release](https://sbox.chomnr.com/superuser/developers/studio/#edit-an-installed-release) instead of creating a second copy.
2. As an owner, open **Modules > Studio** and select **+ New Module**. Replace the template in `main.sbreen` with the contents of the folder's `main.sbreen`.
3. Use **+ New File** for every other `.sbreen` file in the same folder. Keep each filename and paste its contents into the matching file. For example, [Prefixes](../modules/prefixes) needs both `main.sbreen` and `commands.sbreen`.
4. Check **Diagnostics**, fix any errors and choose **Save**. The first save installs the project on this server. It doesn't publish it or subscribe it to updates. Check **Modules > Installed** for its status.

To write your own module, start with [your first sBreen command](https://sbox.chomnr.com/superuser/developers/) or try a [complete example](https://sbox.chomnr.com/superuser/developers/examples/).
