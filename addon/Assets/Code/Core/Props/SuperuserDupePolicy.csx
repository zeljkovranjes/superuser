/// <summary>
/// Which dupes a player may load in Sandbox. The server gets a dupe as plain text and never its Workshop number, so it
/// compares the text with the listed dupes'. It can't tell a player's own saved dupe from a Workshop one, only a copy
/// made on this server from both. Only the Sandbox adapter declares these settings: elsewhere nothing is limited, even
/// with values saved by a Sandbox server.
/// </summary>
public static class SuperuserDupePolicy
{
	public const string Rule = "moderation.dupes";
	public const string Excluded = "moderation.dupe_excluded";
	public const string Blacklist = "moderation.dupe_blacklist";
	public const string Whitelist = "moderation.dupe_whitelist";
	public const string All = "all";
	public const string None = "none";
	const string Group = "Sandbox: Dupes";
	const int HashLength = 32;
	const int LongestNumber = 19;
	const int LongestTitle = 40;

	public static void Declare( SuperuserSettingRegistry registry, SuperuserSettingsFiles files )
	{
		var shared = SuperuserSettingDefinition.SharedSection;
		registry.Declare( new SuperuserSettingDefinition( "moderation", Rule, "choice", All, 0, 0, "all,blacklist,whitelist,none", Group, shared, "Loading dupes",
			"all: any dupe. blacklist: any dupe that isn't on the blacklist. whitelist: only dupes on the whitelist. none: no Workshop dupes. "
			+ "whitelist and none also block players' own saved dupes: the server can't tell those from Workshop dupes. Copies made on this server always work. "
			+ "Ranks > Gameplay sets it for one rank only, not for ranks that inherit from it. Owners are never limited.", false ), files );
		registry.Declare( new SuperuserSettingDefinition( "moderation", Excluded, "list", "", 0, 0, "", Group, shared, "Excluded ranks",
			"These ranks load any dupe, whatever the rules say. Click each rank you want to exclude: a rank that inherits from an excluded one isn't excluded with it.", false ), files );
		registry.Declare( List( Blacklist, "Dupe blacklist",
			"Dupes that can't be loaded where the rule is blacklist. A dupe that was changed and saved again can get past it; against crash dupes use whitelist or none." ), files );
		registry.Declare( List( Whitelist, "Dupe whitelist", "The only dupes that can be loaded where the rule is whitelist. Players' own saved dupes are blocked too, unless they are listed here." ), files );
	}

	static SuperuserSettingDefinition List( string key, string title, string help ) => new SuperuserSettingDefinition( "moderation", key, "list", "", 0, 0, "",
		Group, SuperuserSettingDefinition.SharedSection, title, help, false, "", "asset_picker" );

	public static bool IsList( string key ) => key == Blacklist || key == Whitelist;

	/// <summary>A rank picks its rule. The lists and the exclusions are the server's, with no value for a rank.</summary>
	public static bool ForEveryone( string key ) => IsList( key ) || key == Excluded;

	// ---- Who is limited

	/// <summary>
	/// The rule for a player: "all" for owners and members of an excluded rank, else their own rank's, else the server's.
	/// Unlike other settings a rank doesn't take it from the ranks it inherits, so a rule for guests leaves staff alone.
	/// </summary>
	public static string RuleFor( SuperuserSettingRegistry registry, SuperuserRankResolver resolver, string actor )
	{
		if ( registry.Definition( Rule ) is null ) return All;
		if ( actor is null || resolver is null ) return registry.Value( Rule );
		var ranks = resolver.DirectRanks( actor );
		if ( ranks.Contains( SuperuserGroup.OwnerId ) ) return All;
		foreach ( var rank in registry.Value( Excluded ).Split( ',' ) )
			if ( rank != "" && resolver.InRank( actor, rank ) ) return All;
		return registry.ValueFor( Rule, ranks );
	}

	/// <summary>The list a rule goes by, "" for none.</summary>
	public static string ListOf( string rule ) => rule == "blacklist" ? Blacklist : rule == "whitelist" ? Whitelist : "";

	/// <summary>Whether the server or a rank uses this rule, so its list is worth loading.</summary>
	public static bool Uses( SuperuserSettingRegistry registry, string rule )
		=> registry.Definition( Rule ) is not null && (registry.Value( Rule ) == rule || registry.Overrides( Rule ).Values.Contains( rule ));

	/// <summary>
	/// Why a dupe is refused, or null. <paramref name="made"/>: copied on this server. <paramref name="waiting"/>: part of
	/// the list isn't loaded yet, so a dupe that isn't found may still be on it.
	/// </summary>
	public static string Refusal( string rule, bool made, bool listed, bool waiting )
	{
		if ( made || rule == All ) return null;
		if ( rule == None ) return "Your rank can't load Workshop or saved dupes here. You can still copy and paste what is built on this server.";
		if ( rule == "blacklist" && listed ) return "This dupe is blocked on this server.";
		if ( rule == "whitelist" && listed ) return null;
		if ( waiting ) return "The server is still loading its dupe list. Try again in a moment.";
		return rule == "whitelist" ? "Only dupes on this server's whitelist can be loaded. You can still copy and paste what is built on this server." : null;
	}

	// ---- Entries: what identifies the dupe, then a space and its title. That is its Workshop number, which follows the
	// author's updates, or "<md5>:<length>" of its text for exactly one version

	/// <summary>The Workshop number in a link, Sandbox's dupe.workshop:123 or a plain number; "" without one.</summary>
	public static string Number( string text )
	{
		var value = (text ?? "").Trim();
		if ( value.StartsWith( "dupe.workshop:" ) ) value = value.Substring( 14 );
		else if ( value.Contains( "steamcommunity.com/" ) )
		{
			var at = Math.Max( value.IndexOf( "?id=" ), value.IndexOf( "&id=" ) );
			if ( at < 0 ) return "";
			value = value.Substring( at + 4 );
			var end = 0;
			while ( end < value.Length && value[end] >= '0' && value[end] <= '9' ) end++;
			value = value.Substring( 0, end );
		}

		return IsNumber( value ) ? value : "";
	}

	/// <summary>What identifies exactly this text.</summary>
	public static string Version( int length, string md5 ) => md5.ToLowerInvariant() + ":" + length;

	/// <summary>What identifies an entry's dupe, "" when it names none.</summary>
	public static string Id( string entry )
	{
		var text = (entry ?? "").Trim();
		var space = text.IndexOf( ' ' );
		var id = space < 0 ? text : text.Substring( 0, space );
		return IsVersion( id ) ? id : Number( id );
	}

	public static string Title( string entry )
	{
		var text = (entry ?? "").Trim();
		var space = text.IndexOf( ' ' );
		return space < 0 ? "" : text.Substring( space + 1 ).Trim();
	}

	public static string Entry( string id, string title )
	{
		var clean = new StringBuilder();
		foreach ( var c in title ?? "" )
		{
			var blank = char.IsControl( c ) || char.IsWhiteSpace( c ) || c == ',' || c == ';';
			if ( blank && (clean.Length == 0 || clean[clean.Length - 1] == ' ') ) continue;
			clean.Append( blank ? ' ' : c );
			if ( clean.Length == LongestTitle ) break;
		}

		var name = clean.ToString().Trim();
		return name == "" ? id : id + " " + name;
	}

	public static bool IsNumber( string id )
	{
		if ( string.IsNullOrEmpty( id ) || id.Length > LongestNumber || id[0] == '0' ) return false;
		foreach ( var c in id )
			if ( c < '0' || c > '9' ) return false;
		return true;
	}

	static bool IsVersion( string id )
	{
		if ( id.Length < HashLength + 2 || id[HashLength] != ':' || !IsNumber( id.Substring( HashLength + 1 ) ) ) return false;
		for ( var i = 0; i < HashLength; i++ )
			if ( !(id[i] >= '0' && id[i] <= '9' || id[i] >= 'a' && id[i] <= 'f') ) return false;
		return true;
	}

	/// <summary>Why a list can't hold this, or null.</summary>
	public static string ListRefusal( string value )
	{
		foreach ( var item in value.Split( ',' ) )
			if ( item.Trim() != "" && Id( item ) == "" ) return "Each dupe is a Steam Workshop link or number, like 3857198256.";
		return null;
	}

	/// <summary>Links become numbers, and each dupe is in the list once.</summary>
	public static string Canonical( string value )
	{
		var entries = new List<string>();
		var seen = new HashSet<string>();
		foreach ( var item in value.Split( ',' ) )
		{
			var id = Id( item );
			if ( id != "" && seen.Add( id ) ) entries.Add( Entry( id, Title( item ) ) );
		}

		return string.Join( ",", entries );
	}

	/// <summary>The entry of a list for the same dupe as <paramref name="item"/>, or null.</summary>
	public static string Stored( string list, string item )
	{
		var id = Id( item );
		foreach ( var entry in (list ?? "").Split( ',' ) )
			if ( id != "" && Id( entry ) == id ) return entry;
		return null;
	}
}
