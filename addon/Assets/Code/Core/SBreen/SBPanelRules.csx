/// <summary>Shared bounds on declarations and projected controls. Field values never choose actions.</summary>
public static class SBPanelRules
{
	public const int MaxRows = 200;
	public const int MaxSelected = 32;
	public const double Limit = 1000000000.0;

	// The host projects each checked Label:command toolbar independently for the recipient.
	public static string VisibleActions( SuperuserDispatcher dispatcher, SuperuserRankResolver resolver, string actor, string module, string actions )
	{
		var visible = "";
		foreach ( var pair in actions.Split( ',' ) )
		{
			var name = module + "." + pair.Substring( pair.IndexOf( ':' ) + 1 );
			var command = dispatcher.Find( name );
			if ( command is null || command.Disabled || command.Name != name || dispatcher.OwnerOf( name ) != module ) continue;
			if ( !dispatcher.IsOpen( name ) && !resolver.Explain( actor, command.PermissionFor( resolver, actor ) ).IsAllowed ) continue;
			visible = visible == "" ? pair : visible + "," + pair;
		}
		return visible;
	}

	public static bool Input( string kind ) => kind == "ui.date" || kind == "ui.duration" || kind == "ui.keyBind"
		|| kind == "ui.playerPicker" || kind == "ui.rankPicker";

	public static bool Known( string kind ) => Input( kind ) || kind == "ui.chart" || kind == "ui.progress" || kind == "ui.live"
		|| kind == "ui.tree" || kind == "ui.breadcrumbs" || kind == "ui.accordion" || kind == "ui.when" || kind == "ui.validation"
		|| kind == "ui.confirm" || kind == "ui.toast" || kind == "ui.emptyState";

	public static bool Extended( SBView view )
	{
		if ( view.Kind != "ui.table" ) return Known( view.Kind );
		var args = view.Args;
		return args.ContainsKey( "search" ) || args.ContainsKey( "sort" ) || args.ContainsKey( "descending" )
			|| args.ContainsKey( "bind" ) || args.ContainsKey( "actions" ) || args.ContainsKey( "bulk" )
			|| args.ContainsKey( "query" ) || args.ContainsKey( "inspect" ) || args.ContainsKey( "badge" )
			|| args.ContainsKey( "empty" ) || args.ContainsKey( "emptyIcon" ) || args.ContainsKey( "emptyHint" ) || args.ContainsKey( "filter" );
	}

	public static bool Text( string text, int max ) => !string.IsNullOrWhiteSpace( text ) && text.Length <= max && SBChatText.Clean( text, max ) == text;
	public static bool Numeric( string text ) => SuperuserArgumentParser.IsNumber( text ) && Math.Abs( SuperuserArgumentParser.ReadNumber( text ) ) <= Limit;

	static bool Tone( string tone ) => tone == "accent" || tone == "ok" || tone == "success" || tone == "info" || tone == "warn"
		|| tone == "warning" || tone == "error" || tone == "danger" || tone == "muted";

	public static string Error( SBViewWire node, SBProgram program )
	{
		var args = node.Spec.Args;
		var kind = node.Kind;
		if ( kind == "ui.table" ) return Table( node, program );
		var spec = SBCatalog.Find( kind );
		for ( int i = 0; i < spec.Keys.Count; i++ )
			if ( spec.Required[i] && !args.ContainsKey( spec.Keys[i] ) ) return "Missing " + spec.Keys[i] + ".";
		foreach ( var key in args.Keys )
		{
			var text = args[key];
			if ( !spec.Keys.Contains( key ) ) return "Unknown control option.";
			if ( (key == "bind" || key == "command" || key == "field") && !SBParser.IsId( text ) ) return "Use a local identifier.";
			if ( (key == "label" || key == "title") && !Text( text, 80 ) ) return "Use 1–80 characters for the label.";
			if ( key == "message" && !Text( text, 160 ) ) return "Use 1–160 characters for the message.";
			if ( key == "tone" && !Tone( text ) ) return "Use a semantic tone or accent.";
			if ( key == "open" && text != "true" && text != "false" ) return "Use a boolean open state.";
		}
		var value = node.Arg( "value", -1, "" );
		if ( kind == "ui.date" && value != "" && !Date( value ) ) return "Use a valid YYYY-MM-DD date.";
		if ( kind == "ui.duration" && value != "" && SuperuserDuration.Parse( value ) is null ) return "Use a positive duration or perm.";
		if ( kind == "ui.keyBind" && value != "" && !SBBindKeys.Allowed( value ) ) return "Use a non-reserved key.";
		if ( kind == "ui.tree" ) return Tree( args["items"] );
		if ( kind == "ui.breadcrumbs" ) return Labels( args["items"], 8, true );
		if ( kind == "ui.when" && args["equals"].Length > 512 ) return "Use a comparison of up to 512 characters.";
		if ( kind == "ui.validation" ) return Rule( node, value );
		if ( kind == "ui.live" && !Visible( program, node.Arg( "scope", -1, "server" ), args["field"] ) ) return "Use a declared synced server or player field.";
		if ( kind == "ui.chart" ) return Chart( node, program );
		if ( kind == "ui.progress" )
		{
			var max = node.Arg( "maximum", -1, "100" );
			if ( !Numeric( max ) || !Numeric( value ) || SuperuserArgumentParser.ReadNumber( max ) <= 0.0
				|| SuperuserArgumentParser.ReadNumber( value ) < 0.0 || SuperuserArgumentParser.ReadNumber( value ) > SuperuserArgumentParser.ReadNumber( max ) )
				return "Expected progress between zero and a positive maximum of at most one billion.";
		}
		return "";
	}

	public static bool Date( string text ) => text.Length == 10 && SBCalendar.Call( "date.valid_iso", new List<SBValue> { SBDataValue.Text( text ) } ).Text == "true";

	static bool Visible( SBProgram program, string scope, string name ) => (scope == "server" || scope == "player") && SBParser.IsId( name )
		&& (program is null || program.Data.Visible( scope, name ));

	static string Rule( SBViewWire node, string value )
	{
		var rule = node.Arg( "rule", -1, "required" );
		if ( rule == "required" ) return node.Spec.Args.ContainsKey( "value" ) ? "Required does not take a comparison value." : "";
		if ( !node.Spec.Args.ContainsKey( "value" ) || value.Length > 512 ) return "Supply a comparison of up to 512 characters.";
		if ( rule == "equals" || rule == "notEqual" ) return "";
		if ( (rule == "min" || rule == "max") && Numeric( value ) ) return "";
		return "Expected required, equals, notEqual or a numeric min or max within ±1 billion.";
	}

	public static bool Valid( SBViewWire node, string text )
	{
		var rule = node.Arg( "rule", -1, "required" );
		var value = node.Arg( "value", -1, "" );
		if ( rule == "required" ) return !string.IsNullOrWhiteSpace( text );
		if ( rule == "equals" ) return text == value;
		if ( rule == "notEqual" ) return text != value;
		if ( !Numeric( text ) ) return false;
		var n = SuperuserArgumentParser.ReadNumber( text );
		var bound = SuperuserArgumentParser.ReadNumber( value );
		return rule == "min" ? n >= bound : n <= bound;
	}

	static string Labels( string text, int max, bool distinct )
	{
		var labels = text.Split( ',' );
		if ( labels.Length > max ) return "Use at most " + max + " labels.";
		var seen = distinct ? new HashSet<string>() : null;
		foreach ( var label in labels )
			if ( !Text( label, 48 ) || (distinct && !seen.Add( label )) ) return "Use short labels (1–48 characters), distinct for breadcrumbs.";
		return "";
	}

	static string Tree( string text )
	{
		var rows = text.Split( ';' );
		if ( rows.Length > 64 ) return "Use up to 64 tree items.";
		var depths = new Dictionary<string, int>();
		foreach ( var row in rows )
		{
			var cells = row.Split( ',' );
			if ( cells.Length < 2 || cells.Length > 3 || !SBParser.IsId( cells[0] ) || !Text( cells[1], 48 ) || depths.ContainsKey( cells[0] ) )
				return "Use [id,label] or [id,label,parentId], with unique local IDs and labels up to 48 characters.";
			if ( cells.Length == 3 && (!depths.ContainsKey( cells[2] ) || depths[cells[2]] >= SBViewWire.MaxDepth) )
				return "Place parents before children and keep trees within eight levels.";
			depths[cells[0]] = cells.Length == 2 ? 1 : depths[cells[2]] + 1;
		}
		return "";
	}

	static string Chart( SBViewWire node, SBProgram program )
	{
		var chart = node.Spec.Args["kind"];
		var donut = chart == "donut";
		if ( !donut && chart != "line" && chart != "bar" ) return "Use line, bar or donut.";
		var points = node.Spec.Args["values"].Split( ',' );
		if ( points.Length > (donut ? 6 : 32) ) return "Use up to six slices or 32 points.";
		var positive = false;
		foreach ( var point in points )
		{
			if ( Numeric( point ) )
			{
				var n = SuperuserArgumentParser.ReadNumber( point );
				if ( donut && n < 0.0 ) return "Donut slices must be nonnegative.";
				if ( n > 0.0 ) positive = true;
				continue;
			}
			var path = point.Split( '.' );
			if ( path.Length != 2 || !Visible( program, path[0], path[1] ) ) return "Use numbers within ±1 billion or declared synced server.field or player.field names.";
			if ( program is not null && !SBChecker.Number( program.Data.Field( path[0], path[1] ).Kind ) ) return "Chart fields must be numeric.";
			positive = true;
		}
		if ( donut && !positive ) return "A donut needs a positive total.";
		if ( !node.Spec.Args.ContainsKey( "labels" ) ) return "";
		var labels = node.Spec.Args["labels"];
		if ( labels.Split( ',' ).Length != points.Length ) return "Supply one label per point.";
		return Labels( labels, points.Length, false );
	}

	static string Empty( Dictionary<string, string> args )
	{
		if ( args.ContainsKey( "empty" ) && !Text( args["empty"], 160 ) ) return "Use 1–160 characters for the empty message.";
		if ( args.ContainsKey( "emptyHint" ) && !Text( args["emptyHint"], 160 ) ) return "Use 1–160 characters for the empty hint.";
		if ( args.ContainsKey( "emptyIcon" ) && !Text( args["emptyIcon"], 32 ) ) return "Use a short icon name.";
		return "";
	}

	public static string ZoneMap( SBViewWire node )
	{
		var args = node.Spec.Args;
		var shape = node.Arg( "shape", 1, "" );
		if ( shape != "figure" && shape != "radial" && shape != "grid" ) return "Use figure, radial or grid for ui.zoneMap.";
		if ( args.ContainsKey( "bind" ) && !SBParser.IsId( args["bind"] ) ) return "Bind ui.zoneMap to a local name.";
		if ( args.ContainsKey( "title" ) && !Text( args["title"], 80 ) ) return "Use 1–80 characters for the title.";
		if ( args.ContainsKey( "emptyTab" ) )
		{
			var tab = args["emptyTab"].Split( ':' );
			if ( tab.Length != 2 || !Text( tab[0], 40 ) || !Text( tab[1], 48 ) ) return "Use one Label:Tab pair for emptyTab.";
		}
		return Empty( args );
	}

	static string Table( SBViewWire node, SBProgram program )
	{
		var columns = node.Arg( "columns", 0, "" );
		if ( node.Spec.Args.ContainsKey( "bind" ) && !SBParser.IsId( node.Spec.Args["bind"] ) ) return "Bind the selection to a local name.";
		if ( node.Spec.Args.ContainsKey( "filter" ) && !SBParser.IsId( node.Spec.Args["filter"] ) ) return "Filter by a local bound name.";
		var query = node.Arg( "query", -1, "" );
		if ( node.Spec.Args.ContainsKey( "query" ) && !SBParser.IsId( query ) ) return "Use a local query key.";
		var count = columns.Split( ',' ).Length;
		var bulk = node.Spec.Args.ContainsKey( "bulk" );
		var inspect = node.Arg( "inspect", -1, "" );
		if ( inspect != "" && (!Text( inspect, 48 ) || query == "") ) return "Use a short profile tab name on a queried table.";
		var empty = Empty( node.Spec.Args );
		if ( empty != "" ) return empty;
		if ( node.Spec.Args.ContainsKey( "badge" ) )
		{
			var badge = node.Spec.Args["badge"];
			if ( !SuperuserArgumentParser.IsInteger( badge ) || SuperuserArgumentParser.ReadInteger( badge ) < 0 || SuperuserArgumentParser.ReadInteger( badge ) >= count )
				return "Use a zero-based column index for badge.";
		}
		var keyed = bulk || node.Spec.Args.ContainsKey( "actions" ) || node.Spec.Args.ContainsKey( "bind" );
		var extra = (bulk ? 1 : 0) + (inspect != "" ? 1 : 0);
		var error = Labels( columns, SuperuserUiLimits.MostColumns - extra, false );
		if ( error != "" ) return error;
		foreach ( var key in new[] { "search", "descending" } )
			if ( node.Spec.Args.ContainsKey( key ) && node.Spec.Args[key] != "true" && node.Spec.Args[key] != "false" ) return "Use boolean table options.";
		if ( node.Spec.Args.ContainsKey( "sort" ) )
		{
			var sort = node.Spec.Args["sort"];
			if ( !SuperuserArgumentParser.IsInteger( sort ) || SuperuserArgumentParser.ReadInteger( sort ) < 0 || SuperuserArgumentParser.ReadInteger( sort ) >= count )
				return "Sort by a zero-based column index.";
		}
		if ( query != "" && node.Arg( "rows", 1, "" ) != "" ) return "A queried table supplies rows from on(\"ui.query\").";
		var rows = node.Arg( "rows", 1, "" ).Split( ';' );
		if ( rows.Length > MaxRows ) return "Use up to 200 rows.";
		var keys = keyed ? new HashSet<string>() : null;
		foreach ( var row in rows )
		{
			if ( row == "" ) continue;
			var cells = row.Split( ',' );
			if ( cells.Length != count ) return "Each table row needs one cell per column.";
			if ( keyed && (!Text( cells[0], 64 ) || !keys.Add( cells[0] )) ) return "Use unique first cells (1–64 characters) for selection and actions.";
		}
		foreach ( var key in new[] { "actions", "bulk" } )
		{
			if ( !node.Spec.Args.ContainsKey( key ) ) continue;
			var pairs = node.Spec.Args[key].Split( ',' );
			if ( pairs.Length > 4 ) return "Use up to four actions per toolbar.";
			foreach ( var pair in pairs )
			{
				var parts = pair.Split( ':' );
				if ( parts.Length != 2 || !Text( parts[0], 40 ) || !SBParser.IsId( parts[1] ) ) return "Use Label:command pairs with short labels.";
				if ( program is null ) continue;
				var found = false;
				foreach ( var command in program.Commands )
					if ( command.Name == parts[1] && command.Args.Count > 0 && command.Args[0].Type == "string" ) found = true;
				if ( !found ) return "Table actions require a local command with a string first argument.";
			}
		}
		return "";
	}
}
