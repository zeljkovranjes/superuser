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

Two complete addons are in [`examples`](../examples): [Dice](../examples/minimal) is the smallest useful one, and [Commendations](../examples/full) shows most of the API.

## How it works

- You write one class derived from `SuperuserModule`. The server makes one object of it.
- **Your addon starts off.** Superuser lists it in **Modules > Installed** with the Steam logo and its Workshop ID, or with a globe when it can't tell where the addon comes from. An owner reads what it asks for and turns it on. Superuser remembers that, and asks again when the Workshop item or the permissions you declare change.
- **Off means "not connected to Superuser", not "not running".** s&box runs the code of every mounted addon. Your own components and static constructors run whether or not Superuser is there or an owner turned your addon on.
- What you register in `Start` goes away by itself when the addon stops: when an owner turns it off, when scripts reload and when the map changes.
- An addon whose `OnTick` fails 30 times in a minute, or uses more than 2.5 seconds within 10 seconds, is stopped. Superuser and the other addons keep running. An owner can turn it off and on to try again.
- Nothing else can stop your addon, because a player can cause it. Errors in other events are written to the console, and [slow events pause](#slow-events). **Performance** shows staff what each addon costs.
- s&box cuts off [a loop that never ends](#endless-loops). Your `catch` doesn't see that.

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
if ( TypeLibrary.GetType( "Superuser" ) is not null && Superuser.IsReady() ) Superuser.Notify( player, "Welcome to the arena." );
```

### A newer or older Superuser

`ApiVersion()` says which version of this API you wrote the addon for. Return the number itself (`=> 1`), so Superuser can read it even when your file doesn't load. When a server's Superuser is too old, the Modules page says it must be updated. `Superuser.ApiVersion` is the version a server has.

The names listed in the [reference](#reference) are the contract. They keep working for as long as the API version is supported. Anything else in Superuser's code can change with any update, also when your script can reach it.

An addon written for Superuser's first C# API also uses version 1. Most load again without a change, and an owner has to turn them on.

## Rules that keep addons apart

s&box puts the scripts of all mounted addons into one tree and one set of class names. Two rules follow, and breaking them can stop other addons, Superuser included, from loading:

- **Keep all scripts in one folder of your own**: `Assets/Code/<your addon id>/`. A file at the same path as another addon's file replaces it.
- **Start every class name with your own prefix**: `DiceModule`, `DicePage`. A class name can exist only once.

`check-addon.py` finds both mistakes against Superuser's own names. If an addon replaces one of Superuser's files, staff see a red problem on Home that names the file.

Superuser also refuses an addon, and says why in Modules, when:

- its ID isn't one lowercase word of at most 48 characters, or belongs to Superuser, an installed module or another addon (one that an owner already approved keeps its ID)
- its title or author can be mistaken for Superuser's own
- it declares a permission that is neither its own nor in the [list of actions](#acting-on-players)

## Security

**For server owners.** An addon is full code, not a sandboxed module, and the Superuser Registry doesn't review it. It can read Superuser's data and reach its internal code, also on the machines of your staff. The approval, the marks and the audit entries tell you where something came from. They protect against mistakes, not against an author who means harm. Install addons only from people you trust.

**For authors.**

- Every player has a copy of your scripts and can change what their machine does. Only trust what the server knows. Name a file `*.server.csx` if players must not get its source.
- Check what `OnAsk` receives. Superuser checks who sent it, their permission, the length and the rate. It can't check what the text means.
- Hidden staff stay hidden only if you help. Before you show a player to someone, ask `Superuser.IsHidden( steamId, viewer )`, and treat a hidden player as offline. A `viewer` of null is the server console, which sees everyone: for a line to all players, ask for each of them.
  - These answer for the server and leave nobody out: `Players`, `FindPlayer`, `SessionTime` (above 0 means online), `LastSeen`, `Playtimes`, `OnJoin`, `OnLeave`, `OnChat`, `OnVanish`, `OnReport`, `OnPlayerEvent`, `OnCommandRunning` and `OnCommandRan`.
  - In `OnLeave`, `IsHidden` still answers for someone who left while hidden, so you can keep quiet about it.
- `Punishments`, `Punishment`, `OnPunished` and `OnPunishmentLifted` include staff notes (`Kind` is `note`). Never show those to players.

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
| `Permissions()` | The permissions you use, comma separated: your own, and those of Superuser you need for [`AsServer()`](#acting-as-the-server). The owner approves this list. If you leave it empty, the owner reads that your addon doesn't name its permissions. |
| `CallerPermissions()` | The permissions of Superuser you need only for [`AsCaller()`](#acting-as-the-player-who-ran-your-command). Also approved by the owner. |
| `Requires()` | IDs of modules or addons that must run first, comma separated. |

### Lifecycle

| Member | Called |
|---|---|
| `Start()` | When the addon starts. Register everything here. An exception stops the addon and removes what it registered. |
| `Stop()` | When it stops: turned off, scripts reloaded, or the map changes. Save what isn't saved yet, and remove what you made yourself, such as game objects. |
| `OnTick()` | Every frame while it runs. |

On a map change, Superuser is already going away when `Stop()` runs. You can still read settings and ranks, and read and write your files. Actions are refused and notices reach nobody.

### Events

Where the last column says so, call `Superuser.Cancel()` inside the event to stop it.

| Event | When | Cancel |
|---|---|---|
| `OnCommand( command, caller )` | One of your commands ran. `caller` is null for the console. | |
| `OnAsk( route, caller, body )` | A player's machine asked one of your [routes](#requests-from-players-machines). Return the answer at once: it can't wait for a web request. | |
| `OnFunction( name, steamId, data )` | An sBreen module called one of your [functions](#sbreen-modules). Return the answer. | |
| `OnCommandRunning( command, caller, targets )` | A player is about to run any command. `targets` are Steam IDs. | yes |
| `OnCommandRan( command, caller, targets, outcome )` | That command ended: `success`, `denied`, `failed` and so on. | |
| `OnJoin( player )`, `OnLeave( player )` | A player joined or left. | |
| `OnChat( player, text )` | A public chat message, before anyone sees it. | yes |
| `OnPunished( punishment )` | A ban, gag, warning, note or kick was recorded. Not sent for what your own addon did. | |
| `OnPunishmentLifted( punishment )` | Staff lifted or removed one. One that runs out isn't sent. | |
| `OnReport( report )` | A player sent a report, or staff closed one. | |
| `OnRankChanged( steamId )` | A player was given another rank, or a temporary one ended. Not sent for `/testrank`, a change to a rank itself, or an owner the game makes. | |
| `OnVanish( steamId, hidden )` | Someone became hidden or visible. Not sent when they leave. | |
| `OnSettingChanged( key )` | One of your settings changed. | |
| `OnAnySettingChanged( key )` | Any setting changed. | |
| `OnDamage( victim, attacker )` | Something is about to damage an object. `attacker` may be null. | yes |
| `OnDamageEvent( damage )` | The same with `Victim`, `Attacker`, `Weapon`, `Amount` and `Position`. | yes |
| `OnSpawn( player )` | A player is about to spawn something. | yes |
| `OnTool( player, target )` | A player's tool is about to act. `target` may be null. | yes |
| `OnPlayerEvent( action )` | Spawns and tools with details, and weapons. `action` has `Name` (Sandbox: `prop_spawn`, `tool`, `weapon.pickup`, `weapon.equip`), `Player`, `Target`, `Tool` and `Asset`. | yes |
| `OnPhysgunGrab( grabber, target )`, `OnCarry( player, target )` | Someone is about to grab or carry a player or an object you gave `Superuser.Watch`. | yes |
| `OnMoved( player )` | An addon moved a player on purpose. | |
| `OnRequest( player )` | A player's command reached the server. Only for counting. | |
| `OnSpike( milliseconds )` | A slow server frame, while Performance is recording. | |

Events you can stop, `OnCommand`, `OnAsk`, `OnFunction` and `OnLeave` come while the thing happens. All others come at the end of the same frame.

On a dedicated server, `weapon.equip` is only sent when the server switches the weapon, such as for a tool picked in the menu or after a pickup. s&box doesn't tell it that a player used a number key or the mouse wheel.

The console and the commands `/claim`, `/module`, `/storage` and `/testrank` never reach `OnCommandRunning`, so an addon can't lock an owner out. To stop a punishment before it happens, cancel its command:

```csharp
public override void OnCommandRunning( string command, Connection caller, List<string> targets )
{
	if ( command == "ban" && targets.Contains( _protected ) ) Superuser.Cancel( "This player can't be banned during the event." );
}
```

The player reads the reason with your addon's name in front. `OnChat` works the same way for public chat:

```csharp
public override void OnChat( Connection player, string text )
{
	if ( text.Contains( "badword" ) ) Superuser.Cancel( "Please keep the chat friendly." );
}
```

### Slow events

Your addon has two shares of 250 ms of each second: one for the events in which you can stop damage, spawns, tools, weapons, grabs and chat, and one for everything else but `OnTick`, your commands and requests included. What uses more than its share pauses until it is back at it: about a second after a call of 300 ms, 8 seconds after one of 2 seconds, and never more than 10. The first call of each event after a start doesn't count, because s&box compiles it then.

While the first kind pauses, what you could have stopped is refused, so nobody gets past a protection by overloading it. That is only so for events your script handles. Superuser looks for them in the file with your class derived from `SuperuserModule`, so keep them there and not in another file of a partial class.

While everything else pauses:

- Commands of Superuser and other addons run without `OnCommandRunning`, so a slow addon can't lock staff out.
- Your own commands and requests answer "The addon is busy. Try again in a moment.", and sBreen modules get an empty answer from your functions.
- You hear `OnJoin`, your settings and what happened to punishments, reports, ranks and hidden players afterwards, in order, at most 512 of them. `OnLeave` always comes at once. For a player who left before you heard of them, you get neither.
- `OnCommandRan`, `OnMoved`, `OnRequest` and `OnSpike` are left out.

### Endless loops

s&box ends a call when a loop in one method runs more than 1,000,000 rounds, or when methods call each other more than 128 deep. An empty loop holds the server for about 25 ms until then. A loop inside a loop can hold it for much longer, because each call of a method counts on its own.

No `catch` sees this error, and nothing after it in your code runs except `finally`. Only set fields and change lists in there: the first method or lambda it calls can fail as well. Superuser goes on, and its console names the event:

| Where | What happens |
|---|---|
| `OnTick` | The third time stops the addon. |
| `Start` | The addon fails to start, with the reason in Modules. |
| `Id`, `Title` and the others Superuser asks first | The addon is listed as failed. Other addons are found as usual. |
| `Stop` | The addon stops anyway. What it hasn't saved is lost. On a map change and a shutdown, addons after it can't save in their `Stop` either. |
| `OnLeave` | Addons after yours don't hear that the player left. |
| An event you can stop | What the player did is refused, and such events pause for 10 seconds. |
| `OnCommandRunning` | Every other addon is asked again and may still cancel the command. Yours isn't. So you can hear of one command twice. |
| `OnCommand`, `OnAsk` | The player reads that it failed. |
| `OnFunction` | The sBreen module that called it is switched off too. |
| A panel | Only that panel closes. |

After any other event than `OnTick`, your events pause as described above.

Staff see a red problem on Home that names your addon and the slow event.

## Commands and permissions

```csharp
Superuser.Permission( "arena.open", "Open the arena", "Run /arena.", "moderator", "Arena" );
Superuser.Command( new SuperuserCommandDescriptor( "arena", "arena.open", "Send a player to the arena.", SuperuserExecutionPolicy.ChangesState )
	.Argument( SuperuserArgumentDescriptor.Player( "player", "Who to send.", SuperuserTargetPolicy.PunitiveOnlinePlayer ) )
	.Argument( SuperuserArgumentDescriptor.Duration( "length", "For how long." ).Optional() ) );
```

- `Superuser.Permission( key, title, description, defaultRank )`, and the same with a `category` at the end. The key starts with your ID. If `Permissions()` names any permissions, the key must be one of them. `defaultRank` is `player`, `moderator`, `admin` or `""` for nobody. It counts only the first time a server sees the key; after that, owners decide in **Ranks**.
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
| `Target( steamId )` | Names a player it was about, for the audit log. |

All of these are on `Superuser`: `Superuser.Reply( "Done." )`.

## Settings

```csharp
Superuser.Setting( SuperuserSettingDescriptor.Integer( "arena.size", "Players", 8, 2, 32 ).Describe( "How many players fit." ).Group( "Arena" ) );
Superuser.SettingPreset( "small", "arena.size", "4" );
var size = (int)Superuser.SettingNumber( "arena.size" );
```

`Superuser.Setting( descriptor )` adds a row to the Settings page. The key starts with your ID and a dot. Owners can also give a rank its own value.

| `SuperuserSettingDescriptor` member | Meaning |
|---|---|
| `Boolean( key, title, defaultValue )` | A switch. |
| `Integer`, `Number( key, title, defaultValue, minimum, maximum )` | A whole number, or any number. |
| `Choice( key, title, defaultValue, choices )` | One of a list of single words. |
| `Text`, `List( key, title, defaultValue )` | Text of at most 256 characters; at most 64 items, comma separated. |
| `.Describe( text )`, `.Group( heading )` | The line under the title; the heading it is under. |
| `.Advanced()`, `.OnSharedPage()` | Folded away at first; on the shared page instead of your own section. |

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

`name` is one lowercase word, unique in your addon. `permission` is `""` for any staff member, or for everyone on a HUD. The menu itself opens only for staff: a rank that holds your permission and none of Superuser's staff permissions can't reach your page. An addon has at most 24 of these. The icons are the names in [`SuperuserIconGlyphs.csx`](../addon/Assets/Code/UI/Controls/SuperuserIconGlyphs.csx), such as `flag`, `heart`, `grid` or `timer`.

| `SuperuserPanel` member | Meaning |
|---|---|
| `Build()` | Override it to add your controls. |
| `OnTick()` | Every frame while it shows. Use it and not `Tick`, so an error closes only your panel. |
| `Addon`, `SteamId` | Your ID, and on a profile tab the player. |
| `Ask( route, body, answered )` | Asks your route by its short name. |
| `Has( permission )` | Whether this staff member holds it. For hiding buttons only: the server decides. Always false on a HUD. |
| `Toast( text, tone )`, `Confirm( title, text, button, confirmed )` | A short notice, with the tone `ok`, `info`, `warn` or `error`, but not on a HUD; a question before something final. Both name your addon. |
| `OpenCommand( command, values )` | Opens Superuser's form for one of your commands, with the values filled in. Staff see your addon's name, what it may do for them and every value, and run it themselves. It opens once for each click on a button of your panel, or on the answer to `Confirm`. For a command with an argument that is hidden, such as a `password`, it opens only without values. |
| `Column`, `Row( parent )`, `Card( parent, title )` | Containers with the menu's spacing. |
| `Heading`, `Text`, `Empty( parent, text )`, `Stat( parent, label, value )`, `Badge( parent, text, tone )` | Text. Tones: `ok`, `info`, `warn`, `error`, `muted`. |
| `Button( parent, text, style, clicked )` | Styles: `primary`, `secondary`, `ghost`, `destructive`. Change its `Text`. |
| `Field( parent, placeholder, maximumLength )` | A text field. Read its `Text`. |
| `Toggle( parent, label, on, changed )` | A switch. Read its `Value`, change it with `Set( on, false )`. |
| `Choice( parent, placeholder, changed )` | A dropdown. Fill it with `Add( value, label )`, read its `Value`. |

You can add any s&box panel as well. A HUD gets no Superuser styles, so style it yourself. A HUD that fails disappears.

A panel is made again each time staff open the page. Keep what must last on the server.

## Requests from players' machines

```csharp
// In Start: staff with arena.open may ask, up to 100 characters, 60 times a minute
Superuser.Route( "players", "arena.open", 100, 60 );

public override string OnAsk( string route, Connection caller, string body ) => _players.Count.ToString();
```

- `Superuser.Route( name, permission, maximumLength, perMinute )`. `permission` `""` lets every player ask. At most 16384 characters and 600 a minute. A refusal for a missing permission is in the audit log.
- `caller` comes from the network connection, so a player can't pretend to be someone else.
- **Nobody may have clicked.** Your panel, or a changed copy of it, can send a request at any time. So `AsCaller()` doesn't work in `OnAsk`. For something a staff member decides, make it a command and open it with `OpenCommand`.
- In a panel, `Ask( "players", "", answered )`. In your other client code, `Superuser.Ask( "arena.players", "", answered )` with your ID in front. `answered( ok, text )` gets the answer, or `false` and why not, also when the server doesn't answer within 15 seconds.

## Acting on players

Every action runs Superuser's own command, with its checks, audit entry and history. It returns a result with `IsOk`, `Outcome` and `Message`.

- **Declare the permission of each action you use.** The owner reads a plain line for each before turning your addon on.
- **No action works on an owner, makes one or removes one**, whoever asks.
- **An addon can act 64 times at once, and then once a second.** Bans, kicks and gags count apart from everything else, and each staff member you act for counts apart from the others and from the server. The same player can be noted 5 times at once and then every 10 seconds, and the same for warnings. An action that keeps failing on a player is also limited like that. More are refused with the outcome `cancelled`.
- A refused action costs nothing of the 64.
- The moderation history keeps at most 1,000 notes, warnings and kicks an addon made as the server. When the whole history is full, up to 250 of them age like everyone else's. Past either limit, the addon's own oldest one makes room. Nothing is lost: old records are archived, and warning points still count.

### Acting as the player who ran your command

`AsCaller()` works only inside `OnCommand`. It has that player's permissions and rank, and the audit log names them and your addon. Declare what you use in `CallerPermissions()`. The owner reads, for example, "Can kick players when a staff member uses it."

```csharp
public override string CallerPermissions() => "admin.players.kick";
```

```csharp
var result = AsCaller().Kick( steamId, "Left the arena" );
if ( !result.IsOk ) Superuser.Reply( result.Message );
```

### Acting as the server

`AsServer()` works at any time while the addon runs. Declare what you use in `Permissions()`. The owner reads, for example, "Can ban players without a staff member asking." The audit log names your addon.

### Actions

| Action | Permission to declare |
|---|---|
| `Kick( steamId, reason )` | `admin.players.kick` |
| `Ban( steamId, seconds, reason )` | `admin.players.ban` |
| `Unban( steamId, reason )` | `admin.players.unban` |
| `Gag( steamId, seconds, reason )` | `admin.players.gag` |
| `Ungag( steamId, reason )` | `admin.players.ungag` |
| `Warn( steamId, reason )` | `admin.players.warn` |
| `Unwarn( steamId, warningId, reason )` | `admin.players.unwarn` |
| `Note( steamId, text )` | `admin.players.note` |
| `SetRank( steamId, rank, seconds )` | `admin.ranks.manage` |

`seconds` 0 is permanent, and less than 0 is refused as `invalid`. `ArgSeconds` gives the same unit. `Has( permission )` says whether the actor can use one, and `IsServer` which of the two it is.

## Players, ranks and punishments

| Call on `Superuser` | Answer |
|---|---|
| `Players()`, `FindPlayer( steamId )` | Everyone online; one player or null. Hidden staff are included. |
| `SteamIdOf( player )` | The Steam ID as text. |
| `IsHidden( steamId, viewer )` | Whether to treat that player as offline for `viewer`. |
| `Has( player, permission )`, `HasPlayer( steamId, permission )` | Whether they hold a permission, also when offline. |
| `MayAct( actor, permission, steamId )` | Whether the actor may use it against that player: permission, rank and immunity. |
| `RankOf( steamId )` | Their highest rank: `owner`, a group's ID or `player`. |
| `RanksOf( player )`, `DirectRanksOf( player )` | All ranks that count for them, with or without inherited ones. |
| `Ranks()`, `IsRank( id )`, `RankBelow( actor, rank )` | The server's ranks; whether one exists; whether `actor` is above it (false for null). |
| `HasTemporaryRank( steamId )` | Whether their rank ends on its own. |
| `ActivePunishment( steamId, kind )` | The `ban` or `gag` in force, or null. |
| `Punishments( steamId )`, `Punishment( id )` | Their last 100 records; one record or null. |
| `Playtime( steamId )`, `SessionTime( steamId )`, `Playtimes()` | Seconds played in total, in this session, and for everyone. |
| `SeenName( steamId )`, `Sessions( steamId )`, `LastSeen( steamId )` | Last name, number of visits, last visit in Unix seconds. |
| `IsAdmin( player )`, `HasGamePermission( player, permission )` | For addons that only want to know who is an admin of the game. |

`SuperuserPunishment` has `Id`, `Kind` (`ban`, `gag`, `warn`, `note`, `kick`), `SteamId`, `Actor` (a Steam ID or `console`), `Reason`, `Created`, `Expires`, `Active`, `Lifted`, `LiftedBy` and `Points`. `SuperuserReportInfo` has `Id`, `Reporter`, `SteamId`, `Text`, `State` (`open`, `handled`, `dismissed`) and `ClosedBy`. Times are Unix seconds in UTC.

## Notices

`Superuser.Notify( player, text )` writes a line in one player's chat. The rest are members of your module. They put your addon's name in front and do nothing while it is off:

| Call on your module | Meaning |
|---|---|
| `NotifyStaff( text )` | A line for staff who read the audit log. All addons together may send 10 at once, then one a second. |
| `JoinAlert( player, text, permission )` | Adds a line to the alert staff get about a player who joined. |
| `ShowProblem( name, permission, urgent, title, detail )`, `ClearProblem( name )` | A problem on Home until you clear it or your addon stops. At most 15. |

## Saving data

```csharp
var problem = WriteFile( "scores", "{\"best\":12}" );
if ( problem is not null ) Log.Warning( problem );
var text = ReadFile( "scores" );
```

`ReadFile( name )`, `WriteFile( name, json )`, `DeleteFile( name )` and `ListFiles()` are members of your module. A file is a JSON object of at most 512 KB, and an addon has at most 256. Superuser writes it safely and includes it in its backups. You can write from `Start()` to `Stop()`, not while the addon is off. Save regularly and not only in `Stop()`: when the host of a player-hosted game leaves, its last writes may come too late for the next host.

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
| `Cancel( reason )` | Stops the event you are handling. The player reads the reason for a command or a chat message; you can leave it out. |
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

**It was on and is now off.** The reason is on its page in Modules: another Workshop item, another permission, or an `OnTick` that was too slow, never ended or kept failing.

**"Its events are too slow" on Home.** See [slow events](#slow-events). Do heavy work in steps in `OnTick`, or once in `Start`.

**An action answers `denied`.** `Message` says why: a permission you didn't declare, a player who may not do it, or an owner as the target.

**The page says "This part of the addon failed."** The panel threw an exception. That player's console has the message.
