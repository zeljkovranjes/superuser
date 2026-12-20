/// <summary>Per-instance authority for ui.layoutEditor. Only validated active display fields are published to players.</summary>
public sealed class SBLayoutStore
{
	SBInstance _instance;
	SBLayoutBook _book;
	string _file;
	string _binding = Guid.NewGuid().ToString( "N" );
	SuperuserRateLimiter _edits = new SuperuserRateLimiter( 4, 1 );
	Dictionary<string, SBScoreboardLayout> _examples = new Dictionary<string, SBScoreboardLayout>();
	SBView _source;

	public SBLayoutStore( SBInstance instance )
	{
		_instance = instance;
		_file = (instance.Registry ? "" : "local-") + "sbreen-layouts-v1";
		foreach ( var spec in instance.Program.Ui )
		{
			if ( spec.Kind == "ui.scoreboard" ) _source = spec;
			if ( spec.Kind == "ui.layoutPreset" ) _examples.Add( spec.Args["preset"], SBScoreboardLayout.Build( spec ) );
		}
	}

	SBLayoutBook Book()
	{
		if ( _book is not null ) return _book;
		var loaded = new SBLayoutBook();
		loaded.Load( _instance.State.ReadModuleData( _instance.Program.Id, _file ) );
		_book = loaded;
		return loaded;
	}

	static SBView Bind( SuperuserHostState state, SBProgram program, SBView spec )
	{
		var values = new Dictionary<string, string>();
		foreach ( var setting in program.Settings )
		{
			var key = program.Id + "." + setting.Name;
			var definition = state.Settings.Registry.Definition( key );
			if ( definition is not null && definition.Module == program.Id ) values["settings." + setting.Name] = state.Settings.Registry.Value( key );
		}
		return SBViewWire.Bind( spec, values );
	}

	public static string Active( SuperuserHostState state, SBInstance instance, SBView spec )
	{
		try
		{
			var bound = Bind( state, instance.Program, spec );
			if ( !SBScoreboardLayout.Option( bound, "enabled", true ) ) return null;
			var layout = instance.Program.LayoutPermission == "" ? null : instance.Layouts.Book().Active;
			layout ??= SBScoreboardLayout.Build( bound );
			var noMarkup = layout.Html != "" && !SBScoreboardLayout.Option( bound, "allowMarkup", true );
			var noEffects = layout.Particles && !SBScoreboardLayout.Option( bound, "allowEffects", true );
			// A server-wide restriction overrides a draft without destroying the saved design.
			if ( noMarkup || noEffects )
			{
				layout = layout.Copy();
				if ( noMarkup ) { layout.Html = ""; layout.Css = ""; }
				if ( noEffects ) layout.Particles = false;
			}
			var wire = layout.Encode();
			state.PublicBoard = layout;
			if ( spec.Args.ContainsKey( "custom" ) && layout.Uses( "custom" ) )
				state.BoardField = SBLabelBinding.Find( state, instance.Program.Id + "@" + instance.Program.Version + "/" + spec.Args["custom"] );
			return wire;
		}
		catch ( Exception error )
		{
			Log.Warning( "[sBreen: " + instance.Program.Id + "] Cannot publish layout: " + error.Message );
			return null;
		}
	}

	public static SBLayoutStore Allowed( SuperuserHostState state, Connection caller, string module )
	{
		var actor = SuperuserHostState.PlayerId( caller );
		if ( actor is null || !SuperuserHost.IsHostMachine() || !state.IsReady || state.IsMigrated || state.Resolver is null
			|| state.FindPlayer( actor ) != caller || !state.IsStaff( actor ) ) return null;
		foreach ( var instance in state.Modules.Scripts.Active )
		{
			if ( instance.Failed || instance.Program.Id != module ) continue;
			var permission = instance.Program.LayoutPermission;
			if ( permission != "" && state.Has( actor, permission ) ) return instance.Layouts;
		}
		return null;
	}

	void Change( Connection caller, string op, JsonObject row )
	{
		var state = _instance.State;
		var actor = SuperuserHostState.PlayerId( caller );
		if ( !_edits.Allow( actor, RealTime.Now, 1 ) ) throw new Exception( "Too many changes. Try again shortly." );
		var deleting = op == "delete";
		SuperuserJson.Fields( row, deleting ? "name" : "name,layout", "layout edit" );
		var name = SuperuserJson.Text( row, "name", 40, "layout edit" );
		if ( !deleting )
			foreach ( var example in _examples.Keys ) if ( example.ToLowerInvariant() == name.ToLowerInvariant() ) throw new Exception( "Built-in presets are read-only." );
		var layout = deleting ? null : SBScoreboardLayout.Import( SuperuserJson.Object( row, "layout", "layout edit" ) );
		var audit = Guid.NewGuid().ToString();
		var summary = "[sBreen: " + _instance.Program.Id + "]";
		var action = "layouts." + op;
		var targets = new List<string>();
		var intent = state.Audit( audit, SuperuserAuditStage.Intent, actor, caller.DisplayName, action, summary, targets, "", "" );
		if ( intent is null ) throw new Exception( "Could not audit this change." );
		state.Journal.Begin( intent );
		var success = false;
		try
		{
			_book.Commit( _book.Revision, op, name, layout, text => state.WriteModuleData( _instance.Program.Id, _file, text ) );
			success = true;
		}
		finally
		{
			var outcome = state.Audit( audit, SuperuserAuditStage.Outcome, actor, caller.DisplayName, action, summary, targets,
				success ? "success" : "failed", success ? "Layout saved." : "Layout operation refused." );
			state.Journal.End( state.Store, outcome );
		}
	}

	public JsonObject Handle( SuperuserHost host, Connection caller, JsonObject request )
	{
		SuperuserJson.Fields( request, "version,op,revision,binding,row", "layouts" );
		if ( SuperuserJson.Long( request, "version", "layouts" ) != 1 ) throw new Exception( "Unsupported layout protocol." );
		var op = SuperuserJson.Text( request, "op", 8, "layouts" );
		var revision = SuperuserJson.Long( request, "revision", "layouts" );
		var binding = SuperuserJson.Text( request, "binding", 32, "layouts" );
		var row = SuperuserJson.Object( request, "row", "layouts" );
		var book = Book();
		if ( op == "list" )
		{
			if ( row.Count != 0 ) throw new Exception( "A list request cannot include a layout." );
		}
		else
		{
			if ( op != "apply" && op != "save" && op != "delete" ) throw new Exception( "Unknown layout operation." );
			if ( binding != _binding || revision != book.Revision ) throw new Exception( SBRecordBook.Conflict );
			Change( caller, op, row );
			if ( op == "apply" ) SBHub.Ensure( host ).Publish( host.State );
		}
		var bound = Bind( host.State, _instance.Program, _source );
		var active = book.Active ?? SBScoreboardLayout.Build( bound );
		var rows = new JsonArray();
		foreach ( var key in book.Saved.Keys ) SBLayoutBook.Add( rows, key, book.Saved[key] );
		var examples = new JsonArray();
		foreach ( var key in _examples.Keys ) SBLayoutBook.Add( examples, key, _examples[key] );
		var reply = new JsonObject();
		reply["version"] = JsonValue.Create( 1 );
		reply["binding"] = JsonValue.Create( _binding );
		reply["revision"] = JsonValue.Create( book.Revision );
		reply["error"] = JsonValue.Create( "" );
		reply["active"] = active.Export();
		reply["rows"] = rows;
		reply["examples"] = examples;
		reply["enabled"] = JsonValue.Create( SBScoreboardLayout.Option( bound, "enabled", true ) );
		reply["effects"] = JsonValue.Create( SBScoreboardLayout.Option( bound, "allowEffects", true ) );
		reply["markup"] = JsonValue.Create( SBScoreboardLayout.Option( bound, "allowMarkup", true ) );
		return reply;
	}
}
