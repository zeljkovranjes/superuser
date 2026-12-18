/// <summary>
/// /area (the Area Manager's command) and /propzone (the Gameplay module's, kept as an alias for prop-free areas):
/// drawing, rules, texts, copying and several areas at once. Every change is saved before it is used; the dispatcher
/// has checked the command's permission and audits it.
/// </summary>
public static class SuperuserAreasCommands
{
	public const string ZonePermission = "gameplay.zones";
	public const string Actions = "add,remove,edit,save,cancel,list,message,rule,copy,enable,disable,title,exit,color";
	const int MostNames = 64;

	public static void Register()
	{
		Superuser.Command( new SuperuserCommandDescriptor( "area", SuperuserAreasModule.Manage, "Draw, change, list or remove areas and their rules. Example: /area edit spawn", SuperuserExecutionPolicy.ChangesState )
			.Argument( SuperuserArgumentDescriptor.Choice( "action", "What to do: edit, save, cancel, list, rule, copy, enable, disable, message, title, exit, remove; add takes typed coordinates.", Actions.Split( ',' ).ToList() ) )
			.Argument( SuperuserArgumentDescriptor.Text( "name", "The area's name, for example spawn (several: spawn,lobby)." ).Optional() )
			.Argument( SuperuserArgumentDescriptor.Remainder( "detail", "edit: [color] [height] [depth], or top to aim a new height. rule: <rule> <setting> [value]. copy: the areas to copy to. enable, disable, remove: more areas. message, exit: the text. title: title | subtitle. add: box or polygon coordinates and a message." ).Optional() ) );
	}

	/// <summary>/area, run by the Area Manager.</summary>
	public static void Run( Connection caller )
	{
		var areas = Areas();
		if ( areas is null ) return;
		var action = Superuser.ArgText( "action" );
		var name = Superuser.HasArg( "name" ) ? Superuser.ArgText( "name" ).Trim() : "";
		var detail = Superuser.HasArg( "detail" ) ? Superuser.ArgText( "detail" ) : "";
		if ( action != "add" && name.IndexOf( ',' ) < 0 ) name = Resolve( areas, name );
		Dispatch( areas, caller, action, name, detail );
	}

	/// <summary>/propzone (action, name, color, height), run by the Gameplay module: the same areas, limited to prop-free ones.</summary>
	public static void RunAlias( Connection caller )
	{
		var areas = Areas();
		if ( areas is null ) return;
		var action = Superuser.ArgText( "action" );
		var name = Superuser.HasArg( "name" ) ? Superuser.ArgText( "name" ).ToLowerInvariant() : "";
		if ( action == "list" ) { List( areas, "propzone" ); return; }
		if ( action == "save" || action == "cancel" ) { areas.Builder.Finish( areas, caller, "propzone", action == "save" ); return; }
		if ( SuperuserAreaVolume.NameProblem( name ) is not null || name.Length > 32 ) { Superuser.Refuse( "invalid", "Give an area name of up to 32 characters, e.g. /propzone edit spawn." ); return; }
		var existing = areas.Set.Named( name );
		if ( existing is not null && !SuperuserAreasImport.IsPropFree( existing ) ) { Superuser.Refuse( "invalid", "That area isn't prop-free. Use /area " + action + " " + name + "." ); return; }
		if ( action == "remove" ) { Remove( areas, name, "" ); return; }
		var detail = (Superuser.HasArg( "color" ) ? Superuser.ArgText( "color" ) : "") + " " + (Superuser.HasArg( "height" ) ? Superuser.ArgInteger( "height" ).ToString() : "");
		areas.Builder.Edit( areas, caller, "propzone", name, detail.Trim() );
	}

	static SuperuserAreas Areas()
	{
		var net = SuperuserAreasNet.Find( Game.ActiveScene );
		if ( net is null ) { Superuser.Refuse( "unavailable", "Areas is not running." ); return null; }
		net.Areas.Load( net.Scene );
		return net.Areas;
	}

	// Names are lowercase as /propzone's are; an older area typed with capitals still answers to its exact name
	static string Resolve( SuperuserAreas areas, string name )
	{
		if ( areas.Set.Named( name ) is not null || areas.Builder.Drafted( name ) is not null ) return name;
		return name.ToLowerInvariant();
	}

	static void Dispatch( SuperuserAreas areas, Connection caller, string action, string name, string detail )
	{
		if ( action == "list" ) { List( areas, "area" ); return; }
		if ( action == "save" || action == "cancel" ) { areas.Builder.Finish( areas, caller, "area", action == "save" ); return; }
		if ( name == "" ) { Superuser.Refuse( "invalid", "Give the area's name, for example /area " + action + " spawn." ); return; }
		if ( action == "add" ) Add( areas, name, detail );
		else if ( action == "edit" ) areas.Builder.Edit( areas, caller, "area", name, detail );
		else if ( action == "remove" ) Remove( areas, name, detail );
		else if ( action == "enable" || action == "disable" ) Switch( areas, name + " " + detail, action == "enable" );
		else if ( action == "copy" ) Copy( areas, name, detail );
		else if ( action == "rule" ) Rule( areas, name, detail );
		else if ( action == "color" ) Recolour( areas, name, detail );
		else Texts( areas, action, name, detail );
	}

	static void Recolour( SuperuserAreas areas, string name, string detail )
	{
		var words = ColourWords( detail );
		var colour = words is null ? "" : words.Trim();
		if ( colour == "" || colour.IndexOf( ' ' ) >= 0 || colour[0] != '#' ) { Superuser.Refuse( "invalid", "Choose a color, e.g. #39DCAC." ); return; }
		var names = Names( areas, name );
		if ( names is null ) return;
		System.Func<SuperuserAreaVolume, string> change = volume => volume.Options( colour );
		var problem = Change( areas, names, change );
		if ( problem is not null ) { Superuser.Refuse( "invalid", problem ); return; }
		Superuser.Reply( "Set the colour of " + string.Join( ", ", names ) + " to " + colour + "." );
	}

	/// <summary>/propzone's colour words ("red", "39DCAC", "#39dcac") as #RRGGBB; null when one isn't a colour.</summary>
	public static string ColourWords( string detail )
	{
		var parts = (detail ?? "").Split( ' ', StringSplitOptions.RemoveEmptyEntries );
		for ( var i = 0; i < parts.Length; i++ )
		{
			if ( SuperuserArgumentParser.IsNumber( parts[i] ) ) continue;
			var colour = SuperuserColours.Parse( parts[i] );
			if ( !colour.HasValue ) return null;
			parts[i] = SuperuserColours.Hex( colour.Value );
		}
		return string.Join( " ", parts );
	}

	/// <summary>Area names from a list ("spawn,lobby court"), each once; refuses (with a reply) an unknown or busy one.</summary>
	static List<string> Names( SuperuserAreas areas, string text )
	{
		var names = new List<string>();
		var parts = (text ?? "").Split( new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries );
		for ( var i = 0; i < parts.Length; i++ )
		{
			var name = Resolve( areas, parts[i] );
			if ( names.Contains( name ) ) continue;
			if ( names.Count >= MostNames ) { Superuser.Refuse( "invalid", $"Name up to {MostNames} areas at once." ); return null; }
			if ( areas.Set.Named( name ) is null ) { Superuser.Refuse( "notfound", "No such area on this map: " + name + "." ); return null; }
			if ( areas.Builder.Busy( name ) ) return null;
			names.Add( name );
		}
		if ( names.Count == 0 ) Superuser.Refuse( "invalid", "Name at least one area." );
		return names.Count == 0 ? null : names;
	}

	static void Add( SuperuserAreas areas, string name, string detail )
	{
		SuperuserAreaVolume volume;
		try { volume = SuperuserAreaVolume.Parse( name, detail ); }
		catch ( Exception e ) { Superuser.Refuse( "invalid", e.Message ); return; }
		if ( areas.Builder.Busy( volume.Name ) ) return;
		if ( areas.Set.IsLocal( volume.Name ) ) { Superuser.Refuse( "conflict", "An area drawn on this map already has that name. Pick another name." ); return; }
		var problem = areas.SaveLegacy( SuperuserAreasSet.Replace( areas.Set.Legacy, volume.Name, volume, false ) );
		if ( problem is not null ) { Superuser.Refuse( "conflict", problem ); return; }
		Superuser.Reply( $"Added area {volume.Name}." );
	}

	static void Remove( SuperuserAreas areas, string name, string more )
	{
		var names = Names( areas, name + " " + more );
		if ( names is null ) return;
		var local = areas.Set.Local;
		var legacy = areas.Set.Legacy;
		var firstLocal = areas.Set.IsLocal( names[0] );
		foreach ( var each in names )
		{
			if ( areas.Set.IsLocal( each ) ) local = SuperuserAreasSet.Replace( local, each, null, false );
			else legacy = SuperuserAreasSet.Replace( legacy, each, null, false );
		}
		var problem = Commit( areas, local, legacy );
		if ( problem is not null ) { Superuser.Refuse( "conflict", problem ); return; }
		if ( names.Count > 1 ) Superuser.Reply( "Removed " + names.Count + " areas: " + string.Join( ", ", names ) + "." );
		else if ( firstLocal ) Superuser.Reply( "Removed " + names[0] + " from " + areas.Set.Map + "." );
		else Superuser.Reply( $"Removed area {names[0]}." );
	}

	// Saves whichever list changed: this map's first, then the older one
	static string Commit( SuperuserAreas areas, List<SuperuserAreaVolume> local, List<SuperuserAreaVolume> legacy )
	{
		var mapChanged = !Same( local, areas.Set.Local );
		var legacyChanged = !Same( legacy, areas.Set.Legacy );
		var problem = mapChanged ? areas.SaveMap( local ) : null;
		if ( problem is null && legacyChanged ) problem = areas.SaveLegacy( legacy );
		return problem;
	}

	static bool Same( List<SuperuserAreaVolume> a, List<SuperuserAreaVolume> b )
	{
		if ( a.Count != b.Count ) return false;
		for ( var i = 0; i < a.Count; i++ )
		{
			SuperuserAreaVolume left = a[i];
			SuperuserAreaVolume right = b[i];
			if ( left.Name != right.Name || left.Write().ToJsonString() != right.Write().ToJsonString() ) return false;
		}
		return true;
	}

	/// <summary>Changes copies of these areas with <paramref name="change"/> and saves them in place; null when saved.</summary>
	public static string Change( SuperuserAreas areas, List<string> names, System.Func<SuperuserAreaVolume, string> change )
	{
		List<SuperuserAreaVolume> local;
		List<SuperuserAreaVolume> legacy;
		try
		{
			local = SuperuserAreasSet.Changed( areas.Set.Local, names, change );
			legacy = SuperuserAreasSet.Changed( areas.Set.Legacy, names, change );
		}
		catch ( Exception e ) { return e.Message; }
		var saved = Commit( areas, local, legacy );
		if ( saved is null ) foreach ( var name in names ) areas.Builder.Refresh( name );
		return saved;
	}

	static void Switch( SuperuserAreas areas, string text, bool on )
	{
		var names = Names( areas, text );
		if ( names is null ) return;
		System.Func<SuperuserAreaVolume, string> change = volume => { volume.Enabled = on; return null; };
		var problem = Change( areas, names, change );
		if ( problem is not null ) { Superuser.Refuse( "conflict", problem ); return; }
		Superuser.Reply( (on ? "Enabled " : "Disabled ") + string.Join( ", ", names ) + "." );
	}

	static void Copy( SuperuserAreas areas, string from, string to )
	{
		var source = areas.Set.Named( from );
		if ( source is null ) { Superuser.Refuse( "notfound", "No such area on this map: " + from + "." ); return; }
		var names = Names( areas, to );
		if ( names is null ) return;
		if ( names.Contains( from ) ) { Superuser.Refuse( "invalid", "Pick other areas to copy " + from + "'s rules to." ); return; }
		System.Func<SuperuserAreaVolume, string> change = volume => { volume.Rules.CopyFrom( source.Rules ); return null; };
		var problem = Change( areas, names, change );
		if ( problem is not null ) { Superuser.Refuse( "conflict", problem ); return; }
		Superuser.Reply( "Copied the rules of " + from + " to " + string.Join( ", ", names ) + "." );
	}

	static void Texts( SuperuserAreas areas, string action, string name, string detail )
	{
		var names = Names( areas, name );
		if ( names is null ) return;
		var text = (detail ?? "").Trim();
		var bar = text.IndexOf( '|' );
		var title = action == "title" ? (bar < 0 ? text : text.Substring( 0, bar )).Trim() : "";
		var subtitle = action == "title" && bar >= 0 ? text.Substring( bar + 1 ).Trim() : "";
		var problem = action == "title" ? SuperuserAreaVolume.TextProblem( title, subtitle, "" ) : SuperuserAreaVolume.MessageProblem( text );
		if ( problem is not null ) { Superuser.Refuse( "invalid", problem ); return; }
		System.Func<SuperuserAreaVolume, string> change = volume => { SetText( volume, action, text, title, subtitle ); return null; };
		problem = Change( areas, names, change );
		if ( problem is not null ) { Superuser.Refuse( "conflict", problem ); return; }
		var what = action == "title" ? "title" : action == "exit" ? "exit message" : "enter message";
		Superuser.Reply( (text == "" ? "Cleared the " : "Set the ") + what + " of " + string.Join( ", ", names ) + "." );
	}

	static void SetText( SuperuserAreaVolume volume, string action, string text, string title, string subtitle )
	{
		if ( action == "message" ) volume.Message = text;
		else if ( action == "exit" ) volume.Exit = text;
		else
		{
			volume.Title = title;
			volume.Subtitle = subtitle;
		}
	}

	static void Rule( SuperuserAreas areas, string name, string detail )
	{
		var parts = (detail ?? "").Split( ' ', StringSplitOptions.RemoveEmptyEntries );
		if ( parts.Length < 2 || !SuperuserAreaRule.IsKind( parts[0].ToLowerInvariant() ) ) { Superuser.Refuse( "invalid", SuperuserAreaRule.Usage ); return; }
		var names = Names( areas, name );
		if ( names is null ) return;
		var kind = parts[0].ToLowerInvariant();
		var field = parts[1].ToLowerInvariant();
		var value = parts.Length > 2 ? string.Join( " ", parts, 2, parts.Length - 2 ) : "";
		System.Func<SuperuserAreaVolume, string> change = volume => volume.Rules.Get( kind ).Change( field, value );
		var problem = Change( areas, names, change );
		if ( problem is not null ) { Superuser.Refuse( "invalid", problem ); return; }
		Superuser.Reply( "Changed the " + kind + " rule of " + string.Join( ", ", names ) + "." );
	}

	/// <summary>/area list (and /propzone list, prop-free areas only): the popup's rows; a row opens the area's window.</summary>
	static void List( SuperuserAreas areas, string command )
	{
		var listing = new JsonObject();
		var zones = command == "propzone";
		listing["command"] = JsonValue.Create( command );
		listing["title"] = JsonValue.Create( zones ? "Prop-free zones" : "Areas" );
		listing["search"] = JsonValue.Create( zones ? "Search zones" : "Search areas" );
		listing["create"] = JsonValue.Create( zones ? "New zone" : "New area" );
		listing["empty"] = JsonValue.Create( zones ? "No zones saved on this map. Choose New zone to draw one." : "No areas on this map. Choose New area to draw one." );
		listing["nomatch"] = JsonValue.Create( zones ? "No matching zones." : "No matching areas." );
		listing["map"] = JsonValue.Create( areas.Set.Map );
		if ( areas.Full ) listing["section"] = JsonValue.Create( "areas" );
		var items = new JsonArray();
		var names = new List<string>();
		for ( var i = 0; i < areas.Set.Count; i++ )
		{
			var local = i < areas.Set.Local.Count;
			SuperuserAreaVolume volume = local ? areas.Set.Local[i] : areas.Set.Legacy[i - areas.Set.Local.Count];
			if ( zones && !SuperuserAreasImport.IsPropFree( volume ) ) continue;
			names.Add( volume.Name );
			if ( items.Count < SuperuserCompletion.MaximumListed ) items.Add( Row( volume, local ) );
		}
		listing["zones"] = items;
		SuperuserHost.Find( Game.ActiveScene ).State.Invocation.Listing = listing;
		var shown = names.Count > 64 ? string.Join( ", ", names.Take( 64 ) ) + $" and {names.Count - 64} more" : string.Join( ", ", names );
		Superuser.Reply( (areas.Set.Map == "" ? "No map" : areas.Set.Map) + ": " + (names.Count == 0 ? (zones ? "No prop-free areas." : "No areas.") : shown) );
	}

	// The prop-zone row's words (colour, points, height), then what is only an area's: its rules, every map, off
	static JsonObject Row( SuperuserAreaVolume volume, bool local )
	{
		var points = volume.IsBox ? 4 : volume.Count;
		var height = (int)MathF.Round( volume.Ceiling - volume.Floor );
		var rules = volume.Rules.Summary();
		var item = new JsonObject();
		item["name"] = JsonValue.Create( volume.Name );
		item["color"] = JsonValue.Create( volume.Colour );
		item["detail"] = JsonValue.Create( volume.Colour + "    " + points + " points    " + height + " units high" + (local ? "" : "    every map")
			+ (volume.Enabled ? "" : "    off") + (rules == "" ? "" : "    " + rules) );
		return item;
	}
}
