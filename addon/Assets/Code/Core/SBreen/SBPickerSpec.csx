/// <summary>Compiled per setting. Only Presentation is sent with the permission-filtered settings page.</summary>
public sealed class SBPickerSpec
{
	public const int MaxTabs = 6;
	public const int Batch = 128;
	public static string Parameters( string role ) => role == "getItems" ? "string,string,context" : role == "filterItem" ? "item,string,string,set"
		: role == "validateManualId" || role == "formatManualItem" ? "string" : "";
	public List<SBValue> Items;
	public SBHandler GetItems;
	public SBHandler Filter;
	public SBHandler Validate;
	public SBHandler Format;
	public bool Custom => Items is not null || GetItems is not null;
	public bool Extended;
	public string Permission = "";
	public List<string> Tabs = new List<string>();
	public List<string> Labels = new List<string>();
	public string Add = "";
	public string Remove = "";
	public string Selected = "";
	public string Accent = "";
	public string Placeholder = "";

	public void Records( SBChecker checker, string field, SBNode node )
	{
		var tabs = field == "tabs";
		if ( node.Op != "array" || tabs && (node.Children.Count == 0 || node.Children.Count > MaxTabs) ) throw new Exception( node.Site.At + (tabs ? "Use one to six tabs." : "Use a literal items array.") );
		if ( !tabs ) Items = new List<SBValue>();
		foreach ( var child in node.Children )
		{
			checker.Record( child, tabs ? "tab" : "item", true );
			var row = SBVm.LiteralRecord( child );
			if ( !tabs ) { Items.Add( row ); continue; }
			var id = row.Fields["id"].Text;
			if ( !SBParser.IsId( id ) || Tabs.Contains( id ) ) throw new Exception( child.Site.At + "Use unique lowercase tab IDs." );
			Tabs.Add( id );
			Labels.Add( SBPickerItem.Clean( row.Fields["label"].Text, 24, true, "tab label" ) );
		}
		if ( !tabs ) SBPickerItem.CheckList( Items );
	}

	static SBHandler Resolve( SBProgram program, SBToken site, Dictionary<string, string> args, string role )
	{
		if ( !args.ContainsKey( role ) ) return null;
		var name = args[role];
		if ( !program.Pickers.ContainsKey( name ) || program.Pickers[name].Picker != role )
			throw new Exception( site.At + "Use a local picker." + role + " callback." );
		args.Remove( role );
		return program.Pickers[name];
	}

	static string Label( Dictionary<string, string> args, string key, int max ) => args.ContainsKey( key ) ? SBPickerItem.Clean( args[key], max, true, key ) : "";

	public void Bind( SBProgram program, SBToken site, Dictionary<string, string> args )
	{
		GetItems = Resolve( program, site, args, "getItems" );
		Filter = Resolve( program, site, args, "filterItem" );
		Validate = Resolve( program, site, args, "validateManualId" );
		Format = Resolve( program, site, args, "formatManualItem" );
		if ( (Items is null ? 0 : 1) + (GetItems is null ? 0 : 1) + (args.ContainsKey( "assetSource" ) ? 1 : 0) != 1 )
			throw new Exception( site.At + "Choose exactly one source: assetSource, items or getItems." );
		if ( args.ContainsKey( "perm" ) ) Permission = args["perm"];
		Extended = Custom || Filter is not null || Format is not null || Tabs.Count != 0 || args.ContainsKey( "addLabel" ) || args.ContainsKey( "removeLabel" )
			|| args.ContainsKey( "selectedLabel" ) || args.ContainsKey( "manualIdPlaceholder" ) || args.ContainsKey( "accent" );
		if ( args.ContainsKey( "extendTabs" ) && Tabs.Count == 0 ) throw new Exception( site.At + "extendTabs requires tabs." );
		if ( Tabs.Count == 0 || args.ContainsKey( "extendTabs" ) && args["extendTabs"] == "true" )
		{
			if ( Tabs.Count > MaxTabs - 3 || Tabs.Contains( "all" ) || Tabs.Contains( "blocked" ) || Tabs.Contains( "allowed" ) )
				throw new Exception( site.At + "Extend the default tabs with up to three new IDs." );
			Tabs.Insert( 0, "allowed" ); Tabs.Insert( 0, "blocked" ); Tabs.Insert( 0, "all" );
			Labels.Insert( 0, "Allowed" ); Labels.Insert( 0, "Blocked" ); Labels.Insert( 0, "All" );
		}
		Add = Label( args, "addLabel", 32 );
		Remove = Label( args, "removeLabel", 32 );
		Selected = Label( args, "selectedLabel", 32 );
		Placeholder = Label( args, "manualIdPlaceholder", 128 );
		if ( args.ContainsKey( "accent" ) )
		{
			var name = args["accent"];
			Accent = name == "neutral" ? "muted" : name == "success" || name == "green" ? "ok" : name == "error" || name == "red" ? "error" : name == "warning" ? "warn" : name == "info" ? "info" : "";
			if ( Accent == "" ) throw new Exception( site.At + "Use a semantic picker accent: neutral, success, error, warning or info." );
		}
	}

	public JsonObject Presentation()
	{
		var json = new JsonObject();
		json["tabs"] = SuperuserJson.TextArray( Tabs );
		json["labels"] = SuperuserJson.TextArray( Labels );
		if ( Add != "" ) json["add"] = JsonValue.Create( Add );
		if ( Remove != "" ) json["remove"] = JsonValue.Create( Remove );
		if ( Selected != "" ) json["selected"] = JsonValue.Create( Selected );
		if ( Placeholder != "" ) json["placeholder"] = JsonValue.Create( Placeholder );
		if ( Accent != "" ) json["accent"] = JsonValue.Create( Accent );
		if ( Filter is not null ) json["filter"] = JsonValue.Create( true );
		if ( Format is not null ) json["format"] = JsonValue.Create( true );
		if ( GetItems is not null ) json["live"] = JsonValue.Create( true );
		return json;
	}
}
