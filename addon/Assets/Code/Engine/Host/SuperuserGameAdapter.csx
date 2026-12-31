/// <summary>
/// What Superuser needs from the game it runs in, beyond the engine. A game's adapter derives from this and sits on
/// Superuser's object next to <see cref="SuperuserHost"/> (so it exists on every machine); members name only engine
/// types. Without one, Superuser runs with no game admins, no voice gag, no grab hooks, no game settings and no
/// vanish (there are no bodies to hide).
/// </summary>
public class SuperuserGameAdapter : Component
{
	/// <summary>On the host: whether the game counts this player as an admin (an owner while online).</summary>
	public virtual bool IsGameAdmin( Connection connection ) => false;

	public virtual SuperuserCommandResult Spectate( Connection viewer, Connection target ) =>
		SuperuserCommandResult.Refused( "unsupported", "This game has no spectator camera." );

	/// <summary>On the host, apply one authorized sBreen action to the selected player or map.</summary>
	public virtual SuperuserCommandResult ScriptAction( Connection caller, string module, string verb, Connection target, string value ) =>
		SuperuserCommandResult.Refused( "unsupported", "This game does not support that action." );

	/// <summary>Why this game can't change maps from Superuser, "" when it can.</summary>
	public virtual string MapProblem() => "This game can't change maps from Superuser.";

	/// <summary>
	/// On the host: change to map <paramref name="ident"/> (org.map) after <paramref name="seconds"/>, for a staff member who may
	/// be on another server or the console. Null when it started, else why not.
	/// </summary>
	public virtual string ChangeMap( string actor, string ident, int seconds ) => MapProblem();

	/// <summary>Stops a map change started with <see cref="ChangeMap"/> before it loads. False when there is none.</summary>
	public virtual bool CancelMap() => false;

	/// <summary>Where a change started with <see cref="ChangeMap"/> stands: the map while it is pending, "!" and the reason once it failed, "" for none.</summary>
	public virtual string MapChange() => "";

	/// <summary>Maps to offer, as a JSON array of [ident, title]; may grow while a list is fetched. Any published map can be typed.</summary>
	public virtual string Maps() => "[]";

	/// <summary>Release only the holds and pending actions belonging to this script.</summary>
	public virtual void ScriptStop( string module )
	{
	}

	/// <summary>
	/// On the host: removes everything the player with this Steam ID spawned, as far as the game still knows it is theirs
	/// once they have left. <paramref name="occupied"/>: also what somebody else sits in, after putting them out of it.
	/// </summary>
	public virtual void ClearPlayer( string steamId, bool occupied )
	{
	}

	/// <summary>Whether this game can stop a player's voice reaching everyone.</summary>
	public virtual bool CanGag() => false;

	/// <summary>Optional game-specific roster and native scoreboard adapter. Other games use the shared renderer.</summary>
	public virtual SBRosterGame ScriptRoster() => null;

	public virtual Connection ScriptOwner( GameObject target ) => null;
	/// <summary>True only if ScriptTravel moves the caller safely. Otherwise use a root PlayerController.</summary>
	public virtual bool ProfilePlayerObject( GameObject root ) => false;
	public virtual bool ProfileTravel() => false;
	/// <summary>Opt in only with authoritative spawn records, ProfileOwner and a guarded ProfileChange implementation.</summary>
	public virtual bool ProfileSpawnRecords() => false;
	public virtual bool ProfileNpc( GameObject root ) => false;
	public virtual bool ProfileProp( GameObject root ) => root.Components.Get<Prop>() is not null;
	public virtual Connection ProfileOwner( GameObject root ) => ScriptOwner( root );
	/// <summary>Process one bounded batch. Recheck every recorded owner, immunity and holds. Return null only while more work remains.</summary>
	public virtual SuperuserCommandResult ProfileChange( SuperuserHostState state, SUPerfJob job ) =>
		SuperuserCommandResult.Refused( "unsupported", "The game does not track safe player spawns." );
	public virtual SBHudReadout ScriptHud() => null;
	/// <summary>Client-side game UI bridge. Attach only host-offered actions, and dispose them on reset.</summary>
	public virtual void ScriptMenus( SBMenuService menus ) { }
	public virtual void ScriptMenusClosed() { }
	/// <summary>Game-specific client inventory, including the game's team IDs and menu titles. Append only public entries.</summary>
	public virtual void ScriptInventory( string area, SBMenuInventory inventory ) { }
	public virtual string ScriptHudArea( string element ) => "";
	public virtual bool ScriptContext( Connection actor, GameObject target, string kind ) => false;
	public virtual GameObject ScriptTagProp( SBInstance script, string observedKey ) => null;
	public virtual GameObject ScriptVehicle( Connection actor ) => null;
	public virtual string ScriptGameState() => Game.IsPaused ? "paused" : "playing";
	public virtual void ScriptPropEvents( SBMenuEvents events ) { }
	public virtual SBPropHost ScriptProtection() => null;
	public virtual SBWorldSignalGame ScriptWorld() => null;
	public virtual SBWeaponHost ScriptWeapons() => null;
	public virtual SBInteractions ScriptInteractions() => null;
	public virtual SBContactGame ScriptContacts( SBInstance instance ) => null;
	public virtual bool ScriptTravel( Connection who, string center ) => false;
	public virtual SBValue ScriptQuery( SBInstance instance, string name, List<SBValue> args ) => throw new Exception( "Game queries are not supported in this game." );
	public virtual void ScriptExports( SBAddons addons ) { }

	/// <summary>On every machine, about once a second: stop playing these players' voices (comma separated Steam IDs).</summary>
	public virtual void Silence( string gagged )
	{
	}

	/// <summary>On the host: physgun grabs and pickups of this object reach the modules.</summary>
	public virtual void Watch( GameObject target )
	{
	}

	/// <summary>
	/// On the host: the game's own settings Superuser may change, as JSON {"settings":[{"key","title","description",
	/// "group","section","kind","min","max","step","choices":[],"value","default"}]} (kind bool, number, integer, choice
	/// or text; section "" or "settings" for the shared page). "value" is left out when the game can't read it; then
	/// "last" may hold the value the adapter last saw applied (shown as last seen, the Undo goes back to it, never used to
	/// refuse a change as unchanged), else a change has no Undo. "default" is left out when it has none (then reset is
	/// refused). "" when the game has none. Called when the menu or a command needs it: keep it cheap; the same text is
	/// parsed once.
	/// </summary>
	public virtual string GameSettings() => "";

	/// <summary>Declare game-specific Core policy before the host builds its permissions and starts modules.</summary>
	public virtual void DeclareGamePolicy( SuperuserHostState state )
	{
	}

	/// <summary>Host-only rule list suggestions, as a bounded JSON array of {"key","name","icon"} (icon optional).
	/// Read only for staff with access to a registered_tools list. Cache the snapshot across subscribers.</summary>
	public virtual string RegisteredTools() => "[]";

	/// <summary>Once on the original dedicated host, after journal recovery and as soon as its network is up.</summary>
	public virtual void RestoreGameSettings()
	{
	}

	/// <summary>
	/// On the host: changes one of the game's settings after Superuser checked the caller may (admin.settings.edit or
	/// admin.settings.&lt;key&gt;), audited it and journaled the intent; <c>caller</c> is null for the server console.
	/// Null when it changed, else why not in plain words.
	/// </summary>
	public virtual string ChangeGameSetting( Connection caller, string key, string value ) => "This game has no settings Superuser can change.";

	/// <summary>Whether this game can hide a player's body (vanish); without it /vanish is refused.</summary>
	public virtual bool CanVanish() => false;

	/// <summary>
	/// On every machine: the player's own body object (their pawn, never the seat or vehicle it sits in) while it is in
	/// the scene and active, or null (dead, not spawned yet, or hidden here already). Vanish hides and refuses damage to
	/// this object.
	/// </summary>
	public virtual GameObject Body( Connection player ) => null;

	/// <summary>Optional client-side life check cached for this pawn. Inactive and destroyed bodies are always excluded.</summary>
	public virtual Func<bool> ScriptAlive( GameObject body ) => null;
	public virtual bool LocalNoclip() => false;

	/// <summary>
	/// On the host: the player an object belongs to: the player whose body it is part of, else the owner of its root
	/// (a prop, projectile or weapon they own); null for nobody's.
	/// </summary>
	public virtual Connection PlayerOf( GameObject target )
	{
		return target is null || !target.IsValid() ? null : target.Root.Network.Owner;
	}

	/// <summary>On the host: whether the player sits in a seat or vehicle (a vanished player may not).</summary>
	public virtual bool IsSeated( Connection player ) => false;

	/// <summary>
	/// On a machine that may not see a vanished player: hides their body here, as the engine's own network culling
	/// would (the object goes inactive: no rendering, collision, sounds, voice or nameplate).
	/// </summary>
	public virtual void Conceal( GameObject body )
	{
		body.Enabled = false;
	}

	/// <summary>Shows a body <see cref="Conceal"/> hid again (the vanish ended, or this player may see them now).</summary>
	public virtual void Reveal( GameObject body )
	{
		body.Enabled = true;
	}

	/// <summary>
	/// On every machine, each frame while anyone is vanished (and once more with an empty set after): hide the
	/// vanished players (by <see cref="Connection.Id"/>) from the game's own player lists (<c>canSee</c> false), or
	/// mark them there for staff.
	/// </summary>
	public virtual void ShowVanished( HashSet<Guid> vanished, bool canSee )
	{
	}

	/// <summary>
	/// On a vanished player's own machine, at the start of each tick before their controller reads the input: take
	/// away the actions that would show them or touch the world (shooting, using, dropping, spraying, sitting).
	/// </summary>
	public virtual void Quiet()
	{
	}
}
