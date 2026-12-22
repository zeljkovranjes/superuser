# Extend Superuser with your own Workshop addon

You can write an s&box addon in C# that works with Superuser: commands, permissions, settings, pages in the menu, tabs on player profiles, a HUD, and actions such as kicks and bans. You publish it on the Steam Workshop like any other addon. You don't edit a Superuser file and you don't register anywhere. Superuser finds your class by itself, whichever addon loads first.

This needs Superuser 0.1.20 or newer.

**sBreen or an addon?** An [sBreen module](https://sbox.chomnr.com/superuser/developers/) is sandboxed, installs from the Registry in game and is enough for most ideas. Write an addon when you need the full s&box API, your own files and models, or your own UI.

- [How it works](#how-it-works)
- [Your first addon](#your-first-addon)
- [Publish it](#publish-it)
- [Rules that keep addons apart](#rules-that-keep-addons-apart)
- [Security](#security)
- [Reference](#reference)
- [When something doesn't work](#when-something-doesnt-work)

Two complete addons are in [`examples`](../examples): [Dice](../examples/minimal) is the smallest useful one, and [Commendations](../examples/full) uses every part of the API.

## How it works

- You write one class derived from `SuperuserModule`. The server makes one object of it.
- **Your addon starts off.** Superuser lists it in **Modules > Installed** with the mark **External addon** and its Workshop ID. An owner reads what it asks for and turns it on. Superuser remembers that, and asks again when the Workshop item or the permissions you declare change.
- **Off means "not connected to Superuser", not "not running".** s&box runs the code of every mounted addon. Your own components and static constructors run whether or not Superuser is there or an owner turned your addon on.
- What you register in `Start` goes away by itself when the addon stops: when an owner turns it off, when scripts reload and when the map changes.
- An addon that fails 30 times in a minute, or uses more than 250 ms of every second for 10 seconds, is stopped. Superuser and the other addons keep running. An owner can turn it off and on to try again.

## Your first addon

1. Create an s&box project of the type **addon** for the Sandbox game. Its `.sbproj` holds `"Type": "addon"` and, under `Metadata`, `"ParentPackage": "facepunch.sandbox"`.
2. Make a folder of your own for the scripts: `Assets/Code/dice/`.
3. Put this in `Assets/Code/dice/DiceModule.csx`:

```csharp
public sealed class DiceModule : SuperuserModule
{
	public override string Id() => "dice";
	public override string Title() => "Dice";
	public override string Description() => "Players roll dice in chat with /dice.";
	public override string Author() => "Your name";
	public override string Version() => "1.0.0";
	public override int ApiVersion() => 1;
	public override string Permissions() => "dice.roll";

	public override void Start()
	{
		Superuser.Permission( "dice.roll", "Roll dice", "Run /dice.", "player" );
		Superuser.Command( new SuperuserCommandDescriptor( "dice", "dice.roll", "Roll the dice.", SuperuserExecutionPolicy.ReadOnly ) );
	}

	public override void OnCommand( string command, Connection caller )
	{
		Superuser.Reply( $"You rolled {Game.Random.Int( 1, 6 )}." );
	}
}
```

4. Run a server with Sandbox, Superuser and your addon. Open the menu as an owner, go to **Modules > Installed**, find **Dice** and turn it on.
5. Type `/dice` in chat.

Scripts are `.csx` files in s&box's script language. It is C# with some parts left out: for example, no mutable static fields.

## Publish it

1. Check your names against Superuser's. Download the [`examples`](../examples) folder and run:

   ```
   python3 check-addon.py path/to/your-addon
   ```

2. Set `Version()` and publish the project to the Steam Workshop from the s&box editor, as you would any addon.
3. Say on the Workshop page that it needs Superuser, and add Superuser as a required item so players get both.
4. Test the published item once on a server that isn't your development machine. The Modules page then shows your Workshop ID. While you work from a local project it says **Package unknown**, because the files don't come from the Workshop.

Server owners add your Workshop item to their server next to Superuser. Updates also come from the Workshop. If an update declares another permission, the addon stays off until an owner turns it on again.

### In a game instead of an addon

A script (`.csx`) inside a game's own project can use this API in the same way. It has no Workshop ID of its own, so the Modules page shows **Package unknown**, and an owner has to turn it on like any addon. This works for scripts only: a game's compiled C# code can't use Superuser's classes.

### Without Superuser

If Superuser isn't on the server, s&box doesn't load the files that use its classes, and loads the rest of your addon. Keep the class derived from `SuperuserModule`, your panels and everything else that names a Superuser class in files of their own. Code elsewhere that calls `Superuser` fails only when that line runs, so check first:

```csharp
if ( TypeLibrary.GetType( "Superuser" ) is not null && Superuser.IsReady() ) Superuser.NotifyStaff( "The arena opened." );
```

### A newer or older Superuser

`ApiVersion()` says which version of this API you wrote the addon for. Return the number itself (`=> 1`), so Superuser can read it even when your file doesn't load. When a server's Superuser is too old, the Modules page says it must be updated. `Superuser.ApiVersion` is the version a server has.

The names listed in the [reference](#reference) are the contract. They keep working for as long as the API version is supported. Anything else in Superuser's code can change with any update, also when your script can reach it.

An addon written for Superuser's first C# API, before 2.0, also uses version 1. It loads again without a change when it uses only names in the reference. An owner has to turn it on.

## Rules that keep addons apart

s&box puts the scripts of all mounted addons into one tree and one set of class names. Two rules follow, and breaking them can stop other addons, Superuser included, from loading:

- **Keep all scripts in one folder of your own**: `Assets/Code/<your addon id>/`. A file at the same path as another addon's file replaces it.
- **Start every class name with your own prefix**: `DiceModule`, `DicePage`. A class name can exist only once.

`check-addon.py` finds both mistakes against Superuser's own names. If an addon replaces one of Superuser's files, staff see a red problem on Home that names the file.

Superuser also refuses an addon, and says why in Modules, when:

- its ID isn't one lowercase word of at most 48 characters, or belongs to Superuser, an installed module or another addon (one that an owner already approved keeps its ID)
- its title or author can be mistaken for Superuser's own
- it declares a permission that is neither its own nor in the [list for `AsServer`](#acting-as-the-server)

## Security

**For server owners.** An addon is full code, not a sandboxed module, and the Superuser Registry doesn't review it. It can read Superuser's data and reach its internal code. The approval, the marks and the audit entries tell you where something came from. They protect against mistakes, not against an author who means harm. Install addons only from people you trust.

**For authors.**

- Every player has a copy of your scripts and can change what their machine does. Only trust what the server knows. Name a file `*.server.csx` if players must not get its source.
- Check what `OnAsk` receives. Superuser checks who sent it, their permission, the length and the rate. It can't check what the text means.
- Hidden staff stay hidden only if you help. `Players()`, `FindPlayer`, `OnJoin`, `OnVanish` and the punishment queries answer for the server and leave nobody out. Before you show a player to someone, ask `Superuser.IsHidden( steamId, viewer )`, and treat a hidden player as offline.

---

# Reference

Everything here runs on the server unless it says otherwise.

## Your module: `SuperuserModule`

### Who it is

| Member | Meaning |
|---|---|
| `Id()` | One lowercase word. Your permissions, settings and routes start with it and a dot. Never change it later: saved settings and files belong to it. |
| `Title()`, `Description()`, `Author()` | What staff read. |
| `Version()` | Your version, such as `1.2.0`. sBreen modules need three numbers. |
| `ApiVersion()` | The API you wrote for: `1`. |
| `Permissions()` | The permissions you use, comma separated. The owner approves this list. |
| `Requires()` | IDs of modules or addons that must run first, comma separated. |

`PackageIdent()` and `EnabledByDefault()` are for Superuser's own modules and do nothing in an addon. `MenuPage`, `PlayerProfile` and `InvestigationLogs` are internal: don't override them.

### Lifecycle

| Member | Called |
|---|---|
| `Start()` | When the addon starts. Register everything here. An exception stops the addon and removes what it registered. |
| `Stop()` | When it stops. Remove only what you made yourself, such as game objects. |
| `OnTick()` | Every frame while it runs. |

### Events

Where the last column says so, call `Superuser.Cancel()` inside the event to stop it.

| Event | When | Cancel |
|---|---|---|
| `OnCommand( command, caller )` | One of your commands ran. `caller` is null for the console. | |
| `OnAsk( route, caller, body )` | A player's machine asked one of your [routes](#requests-from-players-machines). Return the answer. | |
| `OnFunction( name, steamId, data )` | An sBreen module called one of your [functions](#sbreen-modules). Return the answer. | |
| `OnCommandRunning( command, caller, targets )` | A player is about to run any command. `targets` are Steam IDs. | yes |
| `OnCommandRan( command, caller, targets, outcome )` | That command ended: `success`, `denied`, `failed` and so on. | |
| `OnJoin( player )`, `OnLeave( player )` | A player joined or left. | |
| `OnChat( player, text )` | A public chat message, before anyone sees it. | yes |
| `OnPunished( punishment )` | A ban, gag, warning, note or kick was recorded. | |
| `OnPunishmentLifted( punishment )` | Staff lifted or removed one. One that runs out isn't sent. | |
| `OnReport( report )` | A player sent a report, or staff closed one. | |
| `OnRankChanged( steamId )` | A rank changed, or a temporary one ended. | |
| `OnVanish( steamId, hidden )` | Someone became hidden or visible. | |
| `OnSettingChanged( key )` | One of your settings changed. | |
| `OnAnySettingChanged( key )` | Any setting changed. | |
| `OnDamage( victim, attacker )` | Something is about to damage an object. `attacker` may be null. | yes |
| `OnSpawn( player )` | A player is about to spawn something. | yes |
| `OnTool( player, target )` | A player's tool is about to act. `target` may be null. | yes |
| `PlayerEvent( name, player, subject, tool, asset, point )` | The same with details, and more. Sandbox: `prop_spawn`, `tool`, `weapon.pickup`, `weapon.equip`. If you override it, `OnSpawn` and `OnTool` aren't called. | yes |
| `OnPhysgunGrab( grabber, target )`, `OnCarry( player, target )` | Someone is about to grab or carry a player or an object you gave `Superuser.Watch`. | yes |
| `OnMoved( player )` | An addon moved a player on purpose. | |
| `OnRequest( player )` | A player's command reached the server. Only for counting. | |
| `OnSpike( milliseconds )` | A slow server frame, while Performance is recording. | |

The console and the commands `/claim`, `/module`, `/storage` and `/testrank` never reach `OnCommandRunning`, so an addon can't lock an owner out. To stop a punishment before it happens, cancel its command:

```csharp
public override void OnCommandRunning( string command, Connection caller, List<string> targets )
{
	if ( command == "ban" && targets.Contains( _protected ) ) Superuser.Cancel();
}
```

`OnChat` works the same way for public chat:

```csharp
public override void OnChat( Connection player, string text )
{
	if ( !text.Contains( "badword" ) ) return;
	Superuser.Cancel();
	Superuser.Notify( player, "Please keep the chat friendly." );
}
```

## Commands and permissions

```csharp
Superuser.Permission( "arena.open", "Open the arena", "Run /arena.", "moderator", "Arena" );
Superuser.Command( new SuperuserCommandDescriptor( "arena", "arena.open", "Send a player to the arena.", SuperuserExecutionPolicy.ChangesState )
	.Argument( SuperuserArgumentDescriptor.Player( "player", "Who to send.", SuperuserTargetPolicy.PunitiveOnlinePlayer ) )
	.Argument( SuperuserArgumentDescriptor.Duration( "length", "For how long." ).Optional() ) );
```

- `Superuser.Permission( key, title, description, defaultRank )`, and the same with a `category` at the end. The key starts with your ID and must be in `Permissions()`. `defaultRank` is `player`, `moderator`, `admin` or `""` for nobody. It counts only the first time a server sees the key; after that, owners decide in **Ranks**.
- `Superuser.Command( descriptor )`. The permission must be registered first. Superuser checks the permission, the arguments and, for a punitive player argument, the rank of the target before it calls `OnCommand`.

| Descriptor member | Meaning |
|---|---|
| `new SuperuserCommandDescriptor( name, permission, description, policy )` | `ReadOnly` for commands that only answer. `ChangesState` for the rest: these are in the audit log. |
| `.Argument( argument )`, `.Alias( name )` | Adds an argument or another name. |
| `SuperuserArgumentDescriptor.Text`, `Remainder`, `Integer`, `Number`, `Boolean`, `Duration( name, description )` | The kinds of argument. `Remainder` takes the rest of the line. |
| `SuperuserArgumentDescriptor.Choice( name, description, choices )` | One of a list. |
| `SuperuserArgumentDescriptor.Player( name, description, policy )` | `OnlinePlayer`, `AnyPlayer`, `PunitiveOnlinePlayer` or `PunitiveAnyPlayer`. Use a punitive one for anything done against someone. |
| `.Optional()`, `.Between( minimum, maximum )` | On an argument. |

Inside `OnCommand`:

| Call | Meaning |
|---|---|
| `HasArg( name )` | Whether an optional argument was given. |
| `ArgText`, `ArgInteger`, `ArgNumber`, `ArgBoolean` | The value. |
| `ArgSeconds( name )` | A duration in seconds; 0 when permanent. |
| `ArgPlayer( name )` | The Steam ID. |
| `ArgConnection( name )` | The online player, or null when offline or hidden from the caller. |
| `Reply( text )` | Adds a line to the answer. |
| `Refuse( outcome, text )` | It wasn't done: `invalid`, `nochange`, `notfound`, `conflict`, `cancelled`, `unsupported` or `failed`, and why. |
| `Undo( line )` | A command line that reverses it. Staff get an Undo button. |
| `Target( steamId )` | Names a player it was about, for the audit log. |

All of these are on `Superuser`: `Superuser.Reply( "Done." )`.

## Settings

```csharp
Superuser.Setting( "arena.size", "integer", "8", 2, 32, "", "Arena", "", "Players", "How many players fit.", false );
Superuser.SettingPreset( "small", "arena.size", "4" );
var size = (int)Superuser.SettingNumber( "arena.size" );
```

`Superuser.Setting( key, kind, defaultValue, min, max, choices, group, section, title, description, advanced )` adds a row to the Settings page. Owners can also give a rank its own value.

- `kind`: `bool`, `number`, `integer`, `choice` (with `choices` comma separated), `text` or `list`
- `group`: the heading it is under. `section`: `""` for your own section, `"settings"` for the shared page. `advanced`: folded away at first

| Call | Meaning |
|---|---|
| `SettingPreset( preset, key, value )` | A value in a named preset, in `Start`. |
| `SettingValue`, `SettingBool`, `SettingNumber( key )` | The server's value. |
| `SettingFor`, `SettingBoolFor`, `SettingNumberFor( key, player )` | The value for this player, with their rank's own value first. |
| `SettingOverrides( key )` | Each rank that has its own value. |

## UI

Write a class derived from `SuperuserPanel` and name it when you register it in `Start`. The panel is made on each player's machine.

```csharp
Superuser.Page( "board", "Arena", "flag", "ArenaPage", "arena.open" );
```

```csharp
public sealed class ArenaPage : SuperuserPanel
{
	Sandbox.UI.Label _players;

	public override void Build()
	{
		var card = Card( this, "Now" );
		_players = Stat( card, "Players", "…" );
		Button( card, "Refresh", "secondary", Refresh );
		Refresh();
	}

	void Refresh() => Ask( "players", "", Show );
	void Show( bool ok, string answer ) => _players.Text = ok ? answer : "?";
}
```

| Register with | Where it shows |
|---|---|
| `Page( name, title, icon, panel, permission )` | A page in the menu's sidebar. |
| `ProfileTab( name, title, panel, permission )` | A tab on every player's profile. `SteamId` is that player. |
| `HomeCard( name, title, panel, permission )` | A card on Home. |
| `SettingsPanel( panel, permission )` | Above your settings. One for each addon. |
| `Hud( name, panel, permission )` | Over the game, for every player who holds the permission. It lets the mouse through. |
| `PlayerAction( name, title, icon, command )` | A button on a player's profile and in their right-click menu. It opens the form of your command, whose first argument must be a player. |

`name` is one lowercase word, unique in your addon. `permission` is `""` for any staff member, or for everyone on a HUD. An addon has at most 24 of these. The icons are the names in [`SuperuserIconGlyphs.csx`](../addon/Assets/Code/UI/Controls/SuperuserIconGlyphs.csx), such as `flag`, `heart`, `grid` or `timer`.

| `SuperuserPanel` member | Meaning |
|---|---|
| `Build()` | Override it to add your controls. |
| `OnTick()` | Every frame while it shows. Use it and not `Tick`, so an error closes only your panel. |
| `Addon`, `SteamId` | Your ID, and on a profile tab the player. |
| `Ask( route, body, answered )` | Asks your route by its short name. |
| `Has( permission )` | Whether this staff member holds it. For hiding buttons only: the server decides. Always false on a HUD. |
| `Toast( text, tone )`, `Confirm( title, text, button, confirmed )` | A short notice; a question before something final. |
| `Column`, `Row( parent )`, `Card( parent, title )` | Containers with the menu's spacing. |
| `Heading`, `Text`, `Empty( parent, text )`, `Stat( parent, label, value )`, `Badge( parent, text, tone )` | Text. Tones: `ok`, `info`, `warn`, `error`, `muted`. |
| `Button( parent, text, style, clicked )` | Styles: `primary`, `secondary`, `ghost`, `destructive`. Change its `Text`. |
| `Field( parent, placeholder, maximumLength )` | A text field. Read its `Text`. |
| `Toggle( parent, label, on, changed )` | A switch. Read its `Value`, change it with `Set( on, false )`. |
| `Choice( parent, placeholder, changed )` | A dropdown. Fill it with `Add( value, label )`, read its `Value`. |

You can add any s&box panel as well. A HUD gets no Superuser styles, so style it yourself.

A panel is made again each time staff open the page. Keep what must last on the server.

## Requests from players' machines

```csharp
// In Start: staff with arena.open may ask, up to 100 characters, 60 times a minute
Superuser.Route( "players", "arena.open", 100, 60 );

public override string OnAsk( string route, Connection caller, string body ) => _players.Count.ToString();
```

- `Superuser.Route( name, permission, maximumLength, perMinute )`. `permission` `""` lets every player ask. At most 16384 characters and 600 a minute. A refusal for a missing permission is in the audit log.
- `caller` comes from the network connection, so a player can't pretend to be someone else.
- In a panel, `Ask( "players", "", answered )`. In your other client code, `Superuser.Ask( "arena.players", "", answered )` with your ID in front. `answered( ok, text )` gets the answer, or `false` and why not, also when the server doesn't answer within 15 seconds.

## Acting on players

Every action runs Superuser's own command, with its checks, audit entry, history and undo. It returns a result with `IsOk`, `Outcome` and `Message`.

### Acting as the player who asked

`AsCaller()` works inside `OnCommand` and `OnAsk`. It has that player's permissions and rank, and the audit log names them and your addon.

```csharp
var result = AsCaller().Kick( steamId, "Left the arena" );
if ( !result.IsOk ) Superuser.Reply( result.Message );
```

### Acting as the server

`AsServer()` works at any time while the addon runs. It can do only what you declared in `Permissions()` and an owner approved. The owner reads a plain line for each, such as "Can ban players without a staff member asking." It never works against an owner and can't make one. The audit log names your addon.

| Action | Permission to declare |
|---|---|
| `Kick( steamId, reason )` | `admin.players.kick` |
| `Ban( steamId, minutes, reason )` | `admin.players.ban` |
| `Unban( steamId, reason )` | `admin.players.unban` |
| `Gag( steamId, minutes, reason )` | `admin.players.gag` |
| `Ungag( steamId, reason )` | `admin.players.ungag` |
| `Warn( steamId, reason )` | `admin.players.warn` |
| `Unwarn( steamId, warningId, reason )` | `admin.players.unwarn` |
| `Note( steamId, text )` | `admin.players.note` |
| `SetRank( steamId, rank, minutes )` | `admin.ranks.manage` |

`minutes` 0 is permanent. `Has( permission )` says whether the actor holds one, and `IsServer` which of the two it is.

## Players, ranks and punishments

| Call on `Superuser` | Answer |
|---|---|
| `Players()`, `FindPlayer( steamId )` | Everyone online; one player or null. Hidden staff are included. |
| `SteamIdOf( player )` | The Steam ID as text. |
| `IsHidden( steamId, viewer )` | Whether to treat that player as offline for `viewer`. |
| `Has( player, permission )`, `HasPlayer( steamId, permission )` | Whether they hold a permission, also when offline. |
| `MayAct( actor, permission, steamId )` | Whether the actor may use it against that player: permission, rank and immunity. |
| `RankOf( steamId )` | Their highest rank: `owner`, a group's ID or `player`. |
| `RanksOf( player )`, `DirectRanksOf( player )` | All ranks that count for them, with or without inherited ones. Don't change the list. |
| `Ranks()`, `IsRank( id )`, `RankBelow( actor, rank )` | The server's ranks; whether one exists; whether `actor` is above it. |
| `HasTemporaryRank( steamId )` | Whether their rank ends on its own. |
| `ActivePunishment( steamId, kind )` | The `ban` or `gag` in force, or null. |
| `Punishments( steamId )`, `Punishment( id )` | Their last 100 records; one record or null. |
| `Playtime( steamId )`, `SessionTime( steamId )`, `Playtimes()` | Seconds played in total, in this session, and for everyone. |
| `SeenName( steamId )`, `Sessions( steamId )`, `LastSeen( steamId )` | Last name, number of visits, last visit in Unix seconds. |
| `IsAdmin( player )`, `HasGamePermission( player, permission )` | For addons that only want to know who is an admin of the game. |

`SuperuserPunishment` has `Id`, `Kind` (`ban`, `gag`, `warn`, `note`, `kick`), `SteamId`, `Actor` (a Steam ID or `console`), `Reason`, `Created`, `Expires`, `Active`, `Lifted`, `LiftedBy` and `Points`. `SuperuserReportInfo` has `Id`, `Reporter`, `SteamId`, `Text`, `State` (`open`, `handled`, `dismissed`) and `ClosedBy`. Times are Unix seconds in UTC.

## Notices

| Call on `Superuser` | Meaning |
|---|---|
| `Notify( player, text )` | A line in one player's chat. |
| `NotifyStaff( text )` | A line for staff who read the audit log. All addons together may send 10 at once, then one a second. |
| `JoinAlert( player, text, permission )` | Adds a line to the alert staff get about a player who joined. |
| `MenuProblem( id, permission, severity, title, detail, section, key )`, `MenuProblemClear( id )` | A problem on Home until you clear it. The ID starts with yours and a dot; `severity` is `red` or `amber`. |

## Saving data

```csharp
var problem = WriteFile( "scores", "{\"best\":12}" );
if ( problem is not null ) Log.Warning( problem );
var text = ReadFile( "scores" );
```

`ReadFile( name )`, `WriteFile( name, json )`, `DeleteFile( name )` and `ListFiles()` are members of your module. A file is a JSON object of at most 512 KB, and an addon has at most 256. Superuser writes it safely and includes it in its backups.

## sBreen modules

An sBreen module can import your addon like another module. An addon with these in `Start`:

```csharp
Superuser.Function( "count" );
Superuser.Event( "given" );
```

can be used so. `1.0.0+` accepts that version and newer ones with the same first number:

```
exports.call("commend@1.0.0+/count", id)
on("hook:commend@1.0.0+/given")(id) { print(id) }
```

`OnFunction` answers calls. `Raise( "given", steamId )` on your module sends the event, and returns false if it couldn't be queued. Text is at most 1024 characters each way. An addon can offer 16 functions and events together, and `Version()` must be three numbers. The sBreen module waits until your addon runs.

## Other calls

| Call on `Superuser` | Meaning |
|---|---|
| `Cancel()` | Stops the event you are handling. |
| `JoinRepeats()` | Inside `OnJoin`: true when the player was already here and your addon just started. |
| `Own( gameObject )` | Keeps an object you made through the game's map cleanup. |
| `Watch( gameObject )` | Sends its physgun grabs and pickups to `OnPhysgunGrab` and `OnCarry`. |
| `Moved( player )` | Say that you teleported or pushed a player, so an anticheat doesn't flag it. |
| `IsReady()` | Whether Superuser runs here as the server and has loaded. |
| `ApiVersion` | The API version of this Superuser. |

## When something doesn't work

**My addon isn't in Modules.** Check that the class derives directly from `SuperuserModule` and that the addon is mounted on the server. Look for `SCR_` lines in the server console: s&box names the file it couldn't load.

**"It needs a newer Superuser."** The server's Superuser is older than your `ApiVersion()`.

**"Didn't load" or nothing at all loads.** A class name is used twice. Run `check-addon.py`, and check other addons on that server.

**It was on and is now off.** The reason is on its page in Modules: another Workshop item, another permission, or too many errors.

**The page says "This part of the addon failed."** The panel threw an exception. That player's console has the message.
