/// <summary>
/// Addon API. Does things on behalf of someone: the player whose command you are handling
/// (<see cref="SuperuserModule.AsCaller"/>) or the server (<see cref="SuperuserModule.AsServer"/>). Every action runs
/// Superuser's own command: the same rank checks, audit entry and history, with your addon named as the source. Each
/// needs a permission the addon declared and an owner approved, and none works on an owner or makes one.
/// Each returns how it ended: <c>IsOk</c>, <c>Outcome</c> and <c>Message</c> in plain words.
/// </summary>
public sealed class SuperuserActor
{
	string _addon;
	string _label;
	Connection _caller;

	/// <summary>Whether it acts as the server; false for a player.</summary>
	public bool IsServer => _caller is null;

	internal SuperuserActor( string addon, string label, Connection caller )
	{
		_addon = addon;
		_label = label;
		_caller = caller;
	}

	/// <summary>Whether it can use one of Superuser's permissions here: your addon declared it, and the player holds it.</summary>
	public bool Has( string permission )
	{
		var state = SuperuserHost.Find( Game.ActiveScene )?.State;
		if ( state is null ) return false;
		var entry = state.Modules.Entry( _addon );
		if ( entry is null || !entry.IsRunning || !SuperuserAddonRules.Grants( entry.Declared, permission, _caller is not null ) ) return false;
		return _caller is null || state.Has( SuperuserHostState.PlayerId( _caller ), permission );
	}

	/// <summary>Kicks an online player.</summary>
	public SuperuserCommandResult Kick( string steamId, string reason ) => Run( SuperuserPermissions.Kick, steamId, With( new List<string> { "kick", steamId }, reason ) );

	/// <summary>Bans a player, online or not. <paramref name="seconds"/> 0 is permanent.</summary>
	public SuperuserCommandResult Ban( string steamId, long seconds, string reason ) => seconds < 0 ? Negative() : Run( SuperuserPermissions.Ban, steamId, With( new List<string> { "ban", steamId, Length( seconds ) }, reason ) );

	/// <summary>Lifts a player's ban.</summary>
	public SuperuserCommandResult Unban( string steamId, string reason ) => Run( SuperuserPermissions.Unban, steamId, With( new List<string> { "unban", steamId }, reason ) );

	/// <summary>Mutes a player's chat and, where the game supports it, their voice. <paramref name="seconds"/> 0 is permanent.</summary>
	public SuperuserCommandResult Gag( string steamId, long seconds, string reason ) => seconds < 0 ? Negative() : Run( SuperuserPermissions.Gag, steamId, With( new List<string> { "gag", steamId, Length( seconds ) }, reason ) );

	/// <summary>Lifts a player's gag.</summary>
	public SuperuserCommandResult Ungag( string steamId, string reason ) => Run( SuperuserPermissions.Ungag, steamId, With( new List<string> { "ungag", steamId }, reason ) );

	/// <summary>Warns a player. The server's own warning rules apply, so enough warnings may punish.</summary>
	public SuperuserCommandResult Warn( string steamId, string reason ) => Run( SuperuserPermissions.Warn, steamId, With( new List<string> { "warn", steamId }, reason ) );

	/// <summary>Removes one warning, by the ID <see cref="SuperuserPunishment.Id"/> gives.</summary>
	public SuperuserCommandResult Unwarn( string steamId, string warningId, string reason ) => Run( SuperuserPermissions.Unwarn, steamId, With( new List<string> { "unwarn", steamId, warningId ?? "" }, reason ) );

	/// <summary>Leaves a note on a player that only staff see.</summary>
	public SuperuserCommandResult Note( string steamId, string text ) => Run( SuperuserPermissions.Note, steamId, With( new List<string> { "note", steamId }, text ) );

	/// <summary>
	/// Sets a player's rank by its ID ("player" for none). <paramref name="seconds"/> 0 is for good; otherwise they go
	/// back to their old rank after it. No addon can make, change or remove an owner, whoever asks.
	/// </summary>
	public SuperuserCommandResult SetRank( string steamId, string rank, long seconds )
	{
		// As /rank reads it: "Owner" is the same rank
		if ( (rank ?? "").Trim().ToLowerInvariant() == SuperuserGroup.OwnerId ) return SuperuserCommandResult.Refused( "denied", "An addon can't make someone an owner." );
		if ( seconds < 0 ) return Negative();
		var tokens = new List<string> { "rank", steamId, rank ?? "" };
		if ( seconds > 0 ) tokens.Add( Length( seconds ) );
		return Run( SuperuserPermissions.RanksManage, steamId, tokens );
	}

	const long MostSeconds = 100L * 365 * 86400;

	// A time that is already over must not become a permanent one
	static SuperuserCommandResult Negative() => SuperuserCommandResult.Refused( "invalid", "A length can't be less than 0 seconds." );

	static string Length( long seconds ) => seconds == 0 ? SuperuserDuration.Permanent().Text() : SuperuserDuration.OfSeconds( Math.Min( seconds, MostSeconds ) ).Text();

	static List<string> With( List<string> tokens, string text )
	{
		var plain = SBChatText.Clean( text ?? "", 256 );
		if ( plain != "" ) tokens.Add( plain );
		return tokens;
	}

	SuperuserCommandResult Run( string permission, string target, List<string> tokens )
	{
		var host = SuperuserHost.Find( Game.ActiveScene );
		var state = host?.State;
		if ( state is null || !SuperuserHost.IsHostMachine() ) return SuperuserCommandResult.Refused( "unsupported", "Actions run on the server only." );
		var entry = state.Modules.Entry( _addon );
		if ( entry is null || !entry.IsRunning && state.Modules.Registering != _addon ) return SuperuserCommandResult.Refused( "denied", "The addon isn't running." );
		if ( !SuperuserSteamId.IsValid( target ) ) return SuperuserCommandResult.Refused( "invalid", $"'{target}' isn't a Steam ID." );
		if ( !SuperuserAddonRules.Grants( entry.Declared, permission, _caller is not null ) )
			return SuperuserCommandResult.Refused( "denied", $"Declare {permission} in {(IsServer ? "Permissions()" : "CallerPermissions()")} first: an owner approves what an addon may do." );
		// Kept past the command it was made for: the player isn't asking for anything any more
		if ( _caller is not null && (state.Modules.Acting != _addon || state.Modules.ActingCaller != _caller) )
			return SuperuserCommandResult.Refused( "denied", "AsCaller() works only while you handle that player's command." );
		// Also an owner who is testing a lower rank
		if ( state.Resolver.TargetImmunity( target ) >= SuperuserOwners.OwnerImmunity ) return SuperuserCommandResult.Refused( "denied", "An addon can't act on an owner." );
		var addons = state.Modules.Addons;
		state.Modules.Settle();
		if ( addons.TooDeep ) return SuperuserCommandResult.Refused( "conflict", "Too many actions started one another." );
		var who = _addon + "|" + (IsServer ? "" : SuperuserHostState.PlayerId( _caller ));
		var action = tokens[0];
		if ( !addons.Budget.Allows( who, action, target, RealTime.NowDouble ) ) return SuperuserCommandResult.Refused( "cancelled", "The addon does this too often. Try again in a moment." );
		var news = addons.News;
		var ledger = state.Data.Ledger;
		var origin = news.Origin;
		var marked = ledger.Addon;
		addons.Depth++;
		news.Origin = _addon;
		ledger.Addon = IsServer ? _addon : "";
		try
		{
			var result = SuperuserCommandRunner.RunAddon( state, host, _caller, _label, tokens );
			if ( result.Outcome != "denied" ) addons.Budget.Spend( who, action, target, result.IsOk, RealTime.NowDouble );
			return result;
		}
		finally
		{
			addons.Depth--;
			news.Origin = origin;
			ledger.Addon = marked;
		}
	}
}
