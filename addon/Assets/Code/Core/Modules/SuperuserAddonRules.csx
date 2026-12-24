/// <summary>What an external addon may call itself and ask for. No engine, so the tests decide the same as the host.</summary>
public static class SuperuserAddonRules
{
	public const int MaximumIdLength = 48;
	public const int MaximumPermissions = 64;

	/// <summary>In front of a Superuser permission the addon uses only for a staff member who runs one of its commands.</summary>
	public const string ForCaller = "caller:";
	public const int MaximumPermissionsLength = MaximumPermissions * (SuperuserKey.MaximumLength + 8);

	// Menu sections, key prefixes and folders Superuser itself uses, besides the IDs no sBreen module may take either
	const string Reserved = ",superuser,admin,audit,evasion,moderation,alerts,home,players,reports,bans,commands,settings,ranks,logs,storage,modules,network,docs,sandbox,core,sbreen,console,server,owner,player,external,";

	// The only things an addon can do through Superuser, and so the only Superuser permissions it can ask for
	static readonly List<string> Actions = new List<string>
	{
		SuperuserPermissions.Kick, SuperuserPermissions.Ban, SuperuserPermissions.Unban, SuperuserPermissions.RanksManage, SuperuserPermissions.Gag,
		SuperuserPermissions.Ungag, SuperuserPermissions.Warn, SuperuserPermissions.Unwarn, SuperuserPermissions.Note
	};

	// Characters that look like a letter in "superuser", each followed by that letter
	const string Lookalikes = "3e5s$sѕsрpеeυuսu";

	/// <summary>Why the addon can't be offered to the owner at all, or null.</summary>
	public static string Problem( string id, string title, string author, int api )
	{
		if ( !SuperuserKey.IsValid( id ) || id.Contains( "." ) || id.Length > MaximumIdLength )
			return $"Its ID '{Brief( id )}' must be one lowercase word of at most {MaximumIdLength} characters.";
		if ( Reserved.Contains( "," + id + "," ) || !SBCompiler.LegalId( id ) ) return $"The ID '{id}' belongs to Superuser.";
		if ( Imitates( title ) ) return "Its title can be mistaken for Superuser's own.";
		if ( Imitates( author ) ) return "Its author can be mistaken for Superuser's own.";
		return Version( api );
	}

	/// <summary>Why this Superuser can't run an addon made for API <paramref name="api"/>, or null.</summary>
	public static string Version( int api )
	{
		if ( api > SuperuserModulePlan.CurrentApi ) return $"It needs a newer Superuser: it uses addon API {api}, this server has {SuperuserModulePlan.CurrentApi}. Update Superuser.";
		if ( api < SuperuserModulePlan.MinimumApi ) return $"It was made for addon API {api}, which this Superuser no longer has. Update the addon.";
		return null;
	}

	/// <summary>Whether a name reads as "superuser" once spaces, marks and lookalike letters are out of the way.</summary>
	public static bool Imitates( string name )
	{
		var plain = new StringBuilder();
		foreach ( var c in (name ?? "").ToLowerInvariant() )
		{
			var same = -1;
			for ( int i = 0; i < Lookalikes.Length && same < 0; i += 2 ) if ( Lookalikes[i] == c ) same = i + 1;
			if ( same >= 0 ) plain.Append( Lookalikes[same] );
			else if ( char.IsLetterOrDigit( c ) ) plain.Append( c );
		}
		return plain.ToString().Contains( "superuser" );
	}

	/// <summary>
	/// The permissions an addon declares, sorted, without repeats: its own (&lt;id&gt;.…), the Superuser ones it uses
	/// when it acts as the server, and with <see cref="ForCaller"/> in front those it uses only as the caller. Throws on
	/// one that is neither.
	/// </summary>
	public static string Declared( string id, string permissions, string callerPermissions )
	{
		var keys = new List<string>();
		foreach ( var part in (permissions ?? "").Split( ',' ) )
		{
			var key = part.Trim();
			if ( key == "" || keys.Contains( key ) ) continue;
			if ( !SuperuserKey.IsValid( key ) || !key.StartsWith( id + "." ) && !Actions.Contains( key ) )
				throw new Exception( $"It declares '{Brief( key )}'. An addon can declare its own permissions ({id}.<name>) and " + string.Join( ", ", Actions ) + "." );
			keys.Add( key );
		}
		foreach ( var part in (callerPermissions ?? "").Split( ',' ) )
		{
			var key = part.Trim();
			// What it may do on its own, it may do for staff
			if ( key == "" || keys.Contains( key ) || keys.Contains( ForCaller + key ) ) continue;
			if ( !Actions.Contains( key ) ) throw new Exception( $"CallerPermissions() names '{Brief( key )}'. It can hold " + string.Join( ", ", Actions ) + "." );
			keys.Add( ForCaller + key );
		}
		if ( keys.Count > MaximumPermissions ) throw new Exception( $"It declares more than {MaximumPermissions} permissions." );
		keys.Sort( ( a, b ) => string.CompareOrdinal( a, b ) );
		return string.Join( ",", keys );
	}

	public static List<string> List( string permissions )
	{
		var keys = new List<string>();
		foreach ( var key in (permissions ?? "").Split( ',' ) ) if ( key != "" ) keys.Add( key );
		return keys;
	}

	/// <summary>Whether an addon that declared <paramref name="declared"/> may use a Superuser permission: on its own, or for the player who runs its command.</summary>
	public static bool Grants( string declared, string permission, bool forCaller )
	{
		var keys = List( declared );
		return keys.Contains( permission ) || forCaller && keys.Contains( ForCaller + permission );
	}

	/// <summary>A declared permission as people read it.</summary>
	public static string Words( string key ) => key.StartsWith( ForCaller ) ? key.Substring( ForCaller.Length ) + " (when staff use it)" : key;

	/// <summary>What it can do through Superuser, one plain line for each Superuser permission it declares.</summary>
	public static List<string> Powers( string id, string permissions )
	{
		var lines = new List<string>();
		foreach ( var key in List( permissions ) )
			if ( key.StartsWith( ForCaller ) ) lines.Add( StaffPower( key.Substring( ForCaller.Length ) ) );
			else if ( !key.StartsWith( id + "." ) ) lines.Add( Power( key ) );
		return lines;
	}

	/// <summary>What it can do when staff run one of its commands, whichever way it declared that.</summary>
	public static List<string> StaffPowers( string permissions )
	{
		var lines = new List<string>();
		foreach ( var key in List( permissions ) )
		{
			var plain = key.StartsWith( ForCaller ) ? key.Substring( ForCaller.Length ) : key;
			if ( Actions.Contains( plain ) ) lines.Add( StaffPower( plain ) );
		}
		return lines;
	}

	// Whole sentences: each is translated as one
	static string StaffPower( string key )
	{
		switch ( key )
		{
			case "admin.players.kick": return "Can kick players when a staff member uses it.";
			case "admin.players.ban": return "Can ban players when a staff member uses it.";
			case "admin.players.unban": return "Can lift bans when a staff member uses it.";
			case "admin.ranks.manage": return "Can change players' ranks when a staff member uses it.";
			case "admin.players.gag": return "Can mute players when a staff member uses it.";
			case "admin.players.ungag": return "Can unmute players when a staff member uses it.";
			case "admin.players.warn": return "Can warn players when a staff member uses it.";
			case "admin.players.unwarn": return "Can remove warnings when a staff member uses it.";
			case "admin.players.note": return "Can add staff notes when a staff member uses it.";
		}
		return key;
	}

	// Switch labels can't name another class's constants in Breen: these are SuperuserPermissions' keys
	static string Power( string key )
	{
		switch ( key )
		{
			case "admin.players.kick": return "Can kick players without a staff member asking.";
			case "admin.players.ban": return "Can ban players without a staff member asking.";
			case "admin.players.unban": return "Can lift bans without a staff member asking.";
			case "admin.ranks.manage": return "Can change players' ranks without a staff member asking.";
			case "admin.players.gag": return "Can mute players without a staff member asking.";
			case "admin.players.ungag": return "Can unmute players without a staff member asking.";
			case "admin.players.warn": return "Can warn players without a staff member asking.";
			case "admin.players.unwarn": return "Can remove warnings without a staff member asking.";
			case "admin.players.note": return "Can add staff notes without a staff member asking.";
		}
		return key;
	}

	public static string PackageWords( string package ) => string.IsNullOrEmpty( package ) ? "an unknown package" : "Workshop item " + package;

	const int MaximumLabel = 40;

	/// <summary>How an addon is named as the source of something in the audit log. Cut, so a long title can't push out what was done.</summary>
	public static string Label( string title, string id, string package )
	{
		var name = new StringBuilder();
		var text = string.IsNullOrWhiteSpace( title ) ? id : title.Trim();
		if ( text.Length > MaximumLabel ) text = text.Substring( 0, MaximumLabel ).Trim() + "…";
		foreach ( var c in text ) name.Append( char.IsControl( c ) || c == '[' || c == ']' ? ' ' : c );
		return (string.IsNullOrEmpty( package ) ? "Unknown source: " : "Steam Workshop: ") + name.ToString().Trim();
	}

	static string Brief( string text )
	{
		var value = text ?? "";
		return value.Length > 64 ? value.Substring( 0, 64 ) + "…" : value;
	}
}
