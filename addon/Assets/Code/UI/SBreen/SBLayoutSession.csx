/// <summary>Trusted bridge between a projected module page and its private layout document. Studio previews never call the host.</summary>
public sealed class SBLayoutSession : Sandbox.UI.Panel
{
	public SBScoreboardLayout Initial { get; private set; }
	public Dictionary<string, SBScoreboardLayout> Presets { get; private set; } = new Dictionary<string, SBScoreboardLayout>();
	public HashSet<string> Builtins { get; private set; } = new HashSet<string>();
	public System.Action Changed;
	public bool Busy { get; private set; }
	public string Error { get; private set; } = "";
	SBViewWire _page;
	SBViewWire _node;
	SuperuserMenuRoot _root;
	Sandbox.UI.Label _policy;
	bool _preview;
	bool _started;
	string _binding = "";
	int _revision;

	public SBLayoutSession( SBViewWire page, SBViewWire node, bool preview, SBProgram program )
	{
		_page = page;
		_node = node;
		_preview = preview;
		AddClass( "sb-layout-session" );
		if ( !preview )
		{
			SuperuserEmptyState.Add( this, SuperuserLocale.Text( "Loading…" ) ).Loading( true );
			return;
		}
		if ( program is null ) return;
		var defaults = new Dictionary<string, string>();
		foreach ( var setting in program.Settings ) defaults["settings." + setting.Name] = setting.Default;
		foreach ( var view in program.Ui )
		{
			if ( view.Kind == "ui.scoreboard" ) Initial = SBScoreboardLayout.From( SBViewWire.Bind( view, defaults ) );
			if ( view.Kind != "ui.layoutPreset" ) continue;
			var name = view.Args["preset"];
			Builtins.Add( name );
			Presets[name] = SBScoreboardLayout.Build( view );
		}
		if ( Initial is null ) SuperuserEmptyState.Add( this, "Check the scoreboard declaration." );
		else SBLayoutEditor.Mount( this, this );
	}

	bool Current()
	{
		if ( _preview || !IsValid || IsDeleting || Parent is null ) return false;
		_root ??= SuperuserMenuSections.Root( this );
		return _root is not null && _root.IsOpen && _root.Data.Has( _node.Arg( "perm", -1, "" ) ) && SBPageActions.Current( _root.Data, _page );
	}

	public override void Tick()
	{
		base.Tick();
		if ( _preview || _started || Busy || !IsVisible || !Current() ) return;
		_started = true;
		Send( "list", new JsonObject(), "" );
	}

	public string Save( string name, SBScoreboardLayout draft ) => Change( "save", name, draft );
	public string Apply( SBScoreboardLayout draft ) => Change( "apply", "", draft );
	public string Remove( string name ) => Change( "delete", name, null );

	string Change( string op, string name, SBScoreboardLayout draft )
	{
		if ( _preview ) return "Studio previews cannot change server layouts.";
		if ( !Current() || Initial is null ) return "Reopen the layout editor to continue.";
		if ( Busy ) return "Waiting for the host.";
		if ( op != "apply" && !SBLayoutBook.ValidName( name ) ) return "Enter a preset name of 1 to 40 characters.";
		if ( Builtins.Contains( name ) ) return "Built-in presets are read-only.";
		var row = new JsonObject();
		row["name"] = JsonValue.Create( name );
		if ( draft is not null )
		{
			try { row["layout"] = draft.Export(); }
			catch ( Exception e ) { return e.Message; }
		}
		Send( op, row, "" );
		return Error;
	}

	void Send( string op, JsonObject row, string warning )
	{
		Error = "";
		var hub = SBHub.Find();
		if ( hub is null ) { Failed( "Layout service disconnected." ); return; }
		Busy = true;
		System.Action<JsonObject> receive = reply =>
		{
			Busy = false;
			if ( !Current() ) { _started = false; return; }
			var error = SuperuserMenuHostRows.Text( reply, "error" );
			if ( error != "" )
			{
				// Reload the revision, never replay a refused write or discard the local draft.
				if ( op != "list" && SuperuserMenuHostRows.Bool( reply, "stale" ) )
					Send( "list", new JsonObject(), "The server layout changed. Your draft was kept. Review the current layout before applying again." );
				else Failed( error );
				return;
			}
			try { Snapshot( reply ); }
			catch ( Exception e ) { Failed( e.Message ); return; }
			Error = warning;
			if ( Changed is not null ) Changed.Invoke();
			else SBLayoutEditor.Mount( this, this );
		};
		hub.Records.Request( _node.Module, op, _revision, row, receive, _binding, false, true );
	}

	void Failed( string message )
	{
		Error = message;
		if ( Changed is not null ) { Changed.Invoke(); return; }
		DeleteChildren( true );
		SuperuserEmptyState.Add( this, message );
		System.Action retry = () => { if ( !Busy ) _started = false; };
		SuperuserEmptyState.Action( this, SuperuserLocale.Text( "Refresh" ), retry );
	}

	void Snapshot( JsonObject reply )
	{
		var initial = SBScoreboardLayout.Import( SuperuserJson.Object( reply, "active", "layouts" ) );
		var presets = new Dictionary<string, SBScoreboardLayout>();
		var examples = new Dictionary<string, SBScoreboardLayout>();
		SBLayoutBook.ReadRows( SuperuserJson.Array( reply, "rows", SBLayoutBook.MaxSaved, "layouts" ), presets );
		SBLayoutBook.ReadRows( SuperuserJson.Array( reply, "examples", SBLayoutBook.MaxExamples, "layouts" ), examples );
		var names = new HashSet<string>();
		foreach ( var key in examples.Keys )
		{
			// A module update may introduce an example with a name already used by a server preset.
			var name = key;
			while ( presets.ContainsKey( name ) ) name += " (built-in)";
			names.Add( name );
			presets.Add( name, examples[key] );
		}
		var revision = reply["revision"].GetValue<int>();
		var binding = SuperuserJson.Text( reply, "binding", 32, "layouts" );
		if ( binding.Length != 32 || revision < 0 ) throw new Exception( "Invalid layout revision." );
		var rules = new List<string>();
		if ( !SuperuserMenuHostRows.Bool( reply, "enabled" ) ) rules.Add( "The game scoreboard is active." );
		if ( !SuperuserMenuHostRows.Bool( reply, "effects" ) ) rules.Add( "Particles are disabled." );
		if ( !SuperuserMenuHostRows.Bool( reply, "markup" ) ) rules.Add( "Custom HTML and CSS are disabled." );
		if ( _policy is null )
		{
			DeleteChildren( true );
			_policy = AddChild( new Sandbox.UI.Label( "", "sb-copy" ) );
		}
		_policy.Text = string.Join( " ", rules );
		_policy.SetClass( "hidden", rules.Count == 0 );
		_binding = binding;
		_revision = revision;
		Initial = initial;
		Presets = presets;
		Builtins = names;
	}
}
