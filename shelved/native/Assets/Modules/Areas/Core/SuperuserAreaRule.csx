/// <summary>
/// One rule of an area (entry, safe, damage, props, tools, physgun, weapons, noclip, vehicles, notify): off by default,
/// and when on it applies to everyone, to everyone except the listed ranks and teams, or only to them. Rank ids are
/// matched as they are; a team is written <c>team:&lt;name&gt;</c> and matches the team a game's
/// <c>SuperuserAreaTeams</c> gives the player (nobody without one). Props, tools and weapons also keep a list of
/// names: everything is restricted ("all"), only the listed ones ("block"), or everything but them ("allow"). A list
/// entry is an exact name or path (mp5, models/dev/box.vmdl), a prefix ending in * (dnf_*), or mount:&lt;ident&gt; for
/// everything a game mount brings (a path starting with mount://&lt;ident&gt;/).
/// </summary>
public sealed class SuperuserAreaRule
{
	public const string Kinds = "entry,safe,damage,props,tools,physgun,weapons,noclip,vehicles,notify";
	public const string Listed = "props,tools,weapons";
	public const int MaxWho = 32;
	public const int MaxItems = 128;
	public const int MaxItem = 256;
	public const int MaxDamage = 1000;
	public const string Usage = "Use /area rule <name> <rule> on|off, or <rule> who|list|mode|amount|carry|clear|use|spawn|enter <value>, or <rule> who-add|who-remove|item-add|item-remove <entry>.";
	/// <summary>The words /area rule takes after the rule's name.</summary>
	public const string Fields = "on,off,who,list,mode,amount,carry,clear,use,spawn,enter,who-add,who-remove,item-add,item-remove";

	public string Kind { get; private set; }
	public bool On { get; set; }
	/// <summary>everyone, except or only.</summary>
	public string Who { get; set; } = "everyone";
	public List<string> Ranks { get; private set; } = new List<string>();
	/// <summary>all, block or allow.</summary>
	public string ListMode { get; set; } = "all";
	public List<string> Items { get; private set; } = new List<string>();
	/// <summary>safe: "pvp" (players hurting players) or "all" (any damage).</summary>
	public string Mode { get; set; } = "pvp";
	/// <summary>damage: points per second.</summary>
	public int Amount { get; set; } = 5;
	/// <summary>entry: players held by a physgun may be brought in.</summary>
	public bool Carry { get; set; }
	/// <summary>props: props already inside are moved out (as prop-free zones did).</summary>
	public bool Clear { get; set; }
	/// <summary>weapons: shots and hits from or into the area don't count.</summary>
	public bool Use { get; set; } = true;
	/// <summary>weapons: weapons can't be spawned or picked up; vehicles: vehicles can't be spawned.</summary>
	public bool Spawn { get; set; } = true;
	/// <summary>vehicles: nobody comes in while in or on a vehicle.</summary>
	public bool Enter { get; set; } = true;

	public SuperuserAreaRule( string kind )
	{
		if ( !IsKind( kind ) ) throw new Exception( "There is no rule called " + kind + "." );
		Kind = kind;
	}

	public static bool IsKind( string kind ) => kind is not null && kind != "" && kind.IndexOf( ',' ) < 0 && ("," + Kinds + ",").Contains( "," + kind + "," );

	public bool HasList => Kind == "props" || Kind == "tools" || Kind == "weapons";

	/// <summary>Bypass is an actor privilege, not a loss of the safe zone's protection or welcome messages.</summary>
	public static bool Bypasses( List<string> ranks, bool granted ) => granted || (ranks is not null && ranks.Count > 0 && ranks[0] == "owner");

	/// <summary>Safe zones always stop forced movement, even a blast with no identified player attacker.</summary>
	public bool Protects( List<string> ranks, string team, bool pvp, bool forced )
	{
		return (forced || pvp || Mode == "all") && Applies( ranks, team );
	}

	/// <summary>Inventory grants (loadout, restored hotbar) are not world pickups or menu spawns.</summary>
	public bool RefusesSpawn( string name, string path, bool inventoryGrant )
	{
		return Spawn && !inventoryGrant && Restricts( name, path );
	}

	public bool RefusesUse( string name, string path ) => Use && Restricts( name, path );

	/// <summary>Whether this rule, while on, applies to a player with these ranks (winner first) and team ("" for none).</summary>
	public bool Applies( List<string> ranks, string team )
	{
		if ( Who == "everyone" ) return true;
		var listed = Names( ranks, team );
		return Who == "only" ? listed : !listed;
	}

	bool Names( List<string> ranks, string team )
	{
		for ( var i = 0; i < Ranks.Count; i++ )
		{
			var entry = Ranks[i];
			if ( team != "" && entry.Length == team.Length + 5 && entry.StartsWith( "team:" ) && string.CompareOrdinal( entry, 5, team, 0, team.Length ) == 0 ) return true;
			for ( var j = 0; ranks is not null && j < ranks.Count; j++ )
				if ( ranks[j] == entry ) return true;
		}
		return false;
	}

	/// <summary>
	/// Whether the list restricts a thing known by a short <paramref name="name"/> (mp5, remover) and its
	/// <paramref name="path"/> (a model or prefab path, "" when it has none), ignoring case.
	/// </summary>
	public bool Restricts( string name, string path )
	{
		if ( ListMode == "all" || !HasList ) return true;
		var listed = Holds( Normal( name ), Normal( path ) );
		return ListMode == "block" ? listed : !listed;
	}

	bool Holds( string name, string path )
	{
		for ( var i = 0; i < Items.Count; i++ )
			if ( Matches( Items[i], name, path ) ) return true;
		return false;
	}

	/// <summary>Whether one list entry names this thing (both already <see cref="Normal"/>).</summary>
	public static bool Matches( string entry, string name, string path )
	{
		if ( entry.StartsWith( "mount:" ) ) return path != "" && path.StartsWith( "mount://" + entry.Substring( 6 ) + "/" );
		if ( entry.EndsWith( "*" ) )
		{
			var prefix = entry.Substring( 0, entry.Length - 1 );
			return (name != "" && name.StartsWith( prefix )) || (path != "" && path.StartsWith( prefix ));
		}
		return (name != "" && entry == name) || (path != "" && entry == path);
	}

	/// <summary>A list entry as it is kept: lower case, trimmed, forward slashes, no "_c" compiled suffix.</summary>
	public static string Normal( string item )
	{
		var name = (item ?? "").Trim().ToLowerInvariant().Replace( '\\', '/' );
		if ( name.EndsWith( "_c" ) ) name = name.Substring( 0, name.Length - 2 );
		return name;
	}

	/// <summary>Null when <paramref name="entry"/> can be listed under "who" (a rank id or team:&lt;name&gt;), else why not.</summary>
	public static string WhoProblem( string entry )
	{
		var name = entry ?? "";
		var key = name.StartsWith( "team:" ) ? name.Substring( 5 ) : name;
		if ( SuperuserKey.IsValid( key ) ) return null;
		return "Use a rank id or team:<name> in lower case, for example admin or team:police.";
	}

	/// <summary>Adds a rank or team; null when added (or already there), else why not.</summary>
	public string AddWho( string entry )
	{
		var name = (entry ?? "").Trim().ToLowerInvariant();
		var problem = WhoProblem( name );
		if ( problem is not null ) return problem;
		if ( Ranks.Contains( name ) ) return null;
		if ( Ranks.Count >= MaxWho ) return $"A rule can name up to {MaxWho} ranks and teams.";
		Ranks.Add( name );
		return null;
	}

	public bool DropWho( string entry ) => Ranks.Remove( (entry ?? "").Trim().ToLowerInvariant() );

	/// <summary>Adds a prop, tool or weapon to the list; null when added (or already there), else why not.</summary>
	public string AddItem( string item )
	{
		if ( !HasList ) return "This rule has no list.";
		var name = Normal( item );
		if ( name == "" || name.Length > MaxItem || name.IndexOf( ',' ) >= 0 || name.IndexOf( ' ' ) >= 0 ) return "Give a name or path without spaces or commas.";
		var star = name.IndexOf( '*' );
		if ( star >= 0 && (star != name.Length - 1 || name.Length < 2) ) return "Use * only at the end, after at least one letter, for example dnf_*.";
		if ( name.StartsWith( "mount:" ) && (star >= 0 || !SuperuserKey.IsValid( name.Substring( 6 ) )) ) return "Write a game mount as mount:<ident>, for example mount:hl2.";
		if ( Items.Contains( name ) ) return null;
		if ( Items.Count >= MaxItems ) return $"A list can hold up to {MaxItems} entries.";
		Items.Add( name );
		return null;
	}

	public bool DropItem( string item ) => Items.Remove( Normal( item ) );

	/// <summary>Sets one of the rule's values by name (who, list, mode, amount, carry, clear, use, spawn, enter); null when set, else why not.</summary>
	public string Set( string field, string value )
	{
		var text = (value ?? "").Trim().ToLowerInvariant();
		var flag = text == "on" || text == "true" || text == "yes";
		var unflag = text == "off" || text == "false" || text == "no";
		if ( field == "who" ) return Choose( text, "everyone,except,only", "who" );
		if ( field == "list" ) return HasList ? Choose( text, "all,block,allow", "list" ) : "This rule has no list.";
		if ( field == "mode" ) return Kind == "safe" ? Choose( text, "pvp,all", "mode" ) : "Only the safe rule has a mode.";
		if ( field == "amount" ) return Damage( text );
		if ( !flag && !unflag ) return "Use on or off.";
		if ( field == "carry" && Kind == "entry" ) Carry = flag;
		else if ( field == "clear" && Kind == "props" ) Clear = flag;
		else if ( field == "use" && Kind == "weapons" ) Use = flag;
		else if ( field == "spawn" && (Kind == "weapons" || Kind == "vehicles") ) Spawn = flag;
		else if ( field == "enter" && Kind == "vehicles" ) Enter = flag;
		else if ( field == "on" ) On = flag;
		else return "The " + Kind + " rule has no setting called " + field + ".";
		return null;
	}

	/// <summary>One /area rule change: on, off, a setting and its value, or a who/item entry added or taken off. Null when changed.</summary>
	public string Change( string field, string value )
	{
		if ( field == "on" || field == "off" ) return Set( "on", field );
		if ( (value ?? "") == "" ) return Usage;
		if ( field == "who-add" ) return AddWho( value );
		if ( field == "who-remove" ) return DropWho( value ) ? null : "That rule doesn't name " + value + ".";
		if ( field == "item-add" ) return AddItem( value );
		if ( field == "item-remove" ) return DropItem( value ) ? null : "That list doesn't hold " + value + ".";
		return Set( field, value );
	}

	string Choose( string text, string choices, string field )
	{
		if ( text == "" || text.IndexOf( ',' ) >= 0 || !("," + choices + ",").Contains( "," + text + "," ) ) return "Use one of: " + choices.Replace( ",", ", " ) + ".";
		if ( field == "who" ) Who = text;
		else if ( field == "list" ) ListMode = text;
		else Mode = text;
		return null;
	}

	string Damage( string text )
	{
		if ( Kind != "damage" ) return "Only the damage rule has an amount.";
		if ( !SuperuserArgumentParser.IsNumber( text ) ) return "Give the damage per second as a whole number.";
		var value = SuperuserArgumentParser.ReadNumber( text );
		if ( value != Math.Floor( value ) || value < 1.0 || value > (double)MaxDamage ) return $"Use 1 to {MaxDamage} damage per second.";
		Amount = (int)value;
		return null;
	}

	/// <summary>Copies every value of <paramref name="other"/> (same kind) into this rule.</summary>
	public void CopyFrom( SuperuserAreaRule other )
	{
		On = other.On;
		Who = other.Who;
		ListMode = other.ListMode;
		Mode = other.Mode;
		Amount = other.Amount;
		Carry = other.Carry;
		Clear = other.Clear;
		Use = other.Use;
		Spawn = other.Spawn;
		Enter = other.Enter;
		Ranks = other.Ranks.ToList();
		Items = other.Items.ToList();
	}

	public JsonObject Write()
	{
		var json = new JsonObject();
		json["on"] = JsonValue.Create( On );
		json["who"] = JsonValue.Create( Who );
		json["ranks"] = SuperuserJson.TextArray( Ranks );
		if ( HasList )
		{
			json["list"] = JsonValue.Create( ListMode );
			json["items"] = SuperuserJson.TextArray( Items );
		}
		if ( Kind == "safe" ) json["mode"] = JsonValue.Create( Mode );
		if ( Kind == "damage" ) json["amount"] = JsonValue.Create( Amount );
		if ( Kind == "entry" ) json["carry"] = JsonValue.Create( Carry );
		if ( Kind == "props" ) json["clear"] = JsonValue.Create( Clear );
		if ( Kind == "weapons" ) json["use"] = JsonValue.Create( Use );
		if ( Kind == "weapons" || Kind == "vehicles" ) json["spawn"] = JsonValue.Create( Spawn );
		if ( Kind == "vehicles" ) json["enter"] = JsonValue.Create( Enter );
		return json;
	}

	/// <summary>A saved rule. Throws in plain words when it is damaged.</summary>
	public static SuperuserAreaRule Read( string kind, JsonObject json )
	{
		var rule = new SuperuserAreaRule( kind );
		rule.On = Flag( json, "on", false );
		var problem = rule.Set( "who", SuperuserJson.Text( json, "who", 16, "area rule" ) );
		var ranks = SuperuserJson.Texts( json, "ranks", MaxWho, 101, "area rule" );
		for ( var i = 0; i < ranks.Count && problem is null; i++ ) problem = rule.AddWho( ranks[i] );
		if ( rule.HasList && problem is null ) problem = rule.ReadList( json );
		if ( kind == "safe" && problem is null ) problem = rule.Set( "mode", SuperuserJson.Text( json, "mode", 16, "area rule" ) );
		if ( kind == "damage" && problem is null ) problem = rule.Damage( SuperuserJson.Long( json, "amount", "area rule" ).ToString() );
		if ( problem is not null ) throw new Exception( "area rule " + kind + ": " + problem );
		rule.Carry = Flag( json, "carry", false );
		rule.Clear = Flag( json, "clear", false );
		rule.Use = Flag( json, "use", true );
		rule.Spawn = Flag( json, "spawn", true );
		rule.Enter = Flag( json, "enter", true );
		return rule;
	}

	string ReadList( JsonObject json )
	{
		var problem = Set( "list", SuperuserJson.Text( json, "list", 16, "area rule" ) );
		var items = SuperuserJson.Texts( json, "items", MaxItems, MaxItem, "area rule" );
		for ( var i = 0; i < items.Count && problem is null; i++ ) problem = AddItem( items[i] );
		return problem;
	}

	static bool Flag( JsonObject json, string name, bool fallback )
	{
		if ( json[name] is null ) return fallback;
		try { return json[name].GetValue<bool>(); }
		catch ( Exception ) { throw new Exception( "area rule: '" + name + "' must be true or false." ); }
	}
}
