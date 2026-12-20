/// <summary>One private, disposable editor VM host. No server entry point, cursor access or command dispatch.</summary>
public sealed class SBEditorSession : SBHost
{
	SBShapeTools _tools;
	SBShapeWorld _world;
	SBEditorStrip _top, _bottom, _strip;
	Dictionary<string, SBHandler> _events = new Dictionary<string, SBHandler>();
	Dictionary<string, string> _values = new Dictionary<string, string>();
	Dictionary<string, string> _bindings = new Dictionary<string, string>();
	bool _playing, _details, _noclip, _started, _dragging;
	string _mode, _primary, _secondary, _volume;
	int _revision = -1, _snap = -1;
	public bool Custom => _events.ContainsKey( "editor.render" );
	public bool Enabled => _events.Count != 0;

	public SBEditorSession( Sandbox.UI.Panel hud, SBShapeTools tools, SBShapeWorld world, string source )
	{
		_tools = tools;
		_world = world;
		try
		{
			foreach ( var handler in new SBParser( source, null ).EditorHandlers() ) _events.Add( handler.Name, handler );
			_bindings.Add( "snap", "g" );
			_bindings.Add( "map", "m" );
			_bindings.Add( "details", "tab" );
			if ( Custom )
			{
				_top = hud.AddChild( new SBEditorStrip( "top" ) );
				_bottom = hud.AddChild( new SBEditorStrip( "bottom" ) );
			}
			tools.Notify = Emit;
		}
		catch ( Exception error ) { Disable( error.Message ); }
	}

	void Disable( string reason )
	{
		_events.Clear();
		_tools.Notify = null;
		if ( _top is not null ) _top.AddClass( "hidden" );
		if ( _bottom is not null ) _bottom.AddClass( "hidden" );
		_tools.Warn( "Editor script stopped. Default controls restored." );
		Log.Warning( "sBreen editor: " + SBChatText.Clean( reason, 180 ) );
	}

	public void Emit( string name, SBValue argument )
	{
		if ( !_events.ContainsKey( name ) ) return;
		try
		{
			var handler = _events[name];
			var locals = new Dictionary<string, SBValue>();
			if ( handler.Args.Count > 0 ) locals[handler.Args[0].Name] = argument;
			_volume = null;
			SBVm.Run( handler, locals, this );
			// Apply after the frame returns. A snapChanged callback cannot request another change.
			if ( _snap >= 0 )
			{
				var step = _snap;
				_snap = -1;
				_tools.SetGrid( step );
			}
		}
		catch ( Exception error ) { Disable( error.Message ); }
	}

	public void View( bool playing, bool noclip )
	{
		_playing = playing;
		_noclip = noclip;
		_details = false;
		_revision = -1;
		if ( !_started )
		{
			_started = true;
			Emit( "editor.open", null );
		}
		Emit( "editor.view", null );
	}

	public void Draw( bool details, bool noclip )
	{
		if ( _noclip != noclip )
		{
			_noclip = noclip;
			_revision = -1;
			Emit( "editor.noclipChanged", null );
		}
		if ( !Custom ) return;
		if ( _revision == _tools.Revision && _details == details && _mode == _world.Mode && _dragging == _tools.Dragging
			&& _primary == _world.Action && _secondary == _world.Secondary ) return;
		_revision = _tools.Revision;
		_details = details;
		_mode = _world.Mode;
		_dragging = _tools.Dragging;
		_primary = _world.Action;
		_secondary = _world.Secondary;
		_top.Begin();
		_bottom.Begin();
		_strip = null;
		Emit( "editor.render", null );
		if ( !Custom ) return;
		_top.End();
		_bottom.End();
	}

	void Bind( string action, string key )
	{
		key = key.ToLowerInvariant();
		if ( !SBParser.IsId( action ) || (!_bindings.ContainsKey( action ) && (_bindings.Count >= 12 || Fixed( action ) != "" && action != "undo" && action != "redo")) )
			throw new Exception( "Invalid or reserved editor action." );
		if ( key != "tab" && (key.Length != 1 || !"bghijklmnpuxz".Contains( key )) ) throw new Exception( "Unsupported editor key." );
		foreach ( var other in _bindings.Keys ) if ( other != action && _bindings[other] == key ) throw new Exception( "Editor shortcut already in use." );
		_bindings[action] = key;
	}

	static string Fixed( string action )
	{
		switch ( action )
		{
			case "primary": return "LMB";
			case "secondary": return "RMB";
			case "wheel": return "Scroll";
			case "confirm": return "Enter";
			case "cancel": return "Esc";
			case "undo": return "Ctrl+Z";
			case "redo": return "Ctrl+R";
			case "noclip": return Input.GetButtonOrigin( "noclip" ) ?? "Unbound";
		}
		return "";
	}

	string Caption( string action )
	{
		if ( !_bindings.ContainsKey( action ) )
		{
			var text = Fixed( action );
			if ( text == "" ) throw new Exception( "No shortcut bound to " + action );
			return text;
		}
		var key = _bindings[action];
		return key == "tab" ? "Tab" : key.ToUpperInvariant();
	}

	public string Shortcut( bool details )
	{
		if ( Input.Keyboard.Down( "ctrl" ) || Input.Keyboard.Down( "lctrl" ) || Input.Keyboard.Down( "rctrl" ) ) return "";
		foreach ( var action in _bindings.Keys )
		{
			if ( details && action != "details" && action != "map" ) continue;
			if ( !Input.Keyboard.Pressed( _bindings[action] ) ) continue;
			if ( !details ) Emit( "editor.shortcut", SBDataValue.Text( action ) );
			return action;
		}
		return "";
	}

	void DrawItem( string name, List<SBValue> args )
	{
		if ( name == "editor.strip" )
		{
			var anchor = args[0].Text;
			_strip = anchor == "top" ? _top : anchor == "bottom" ? _bottom : null;
			if ( _strip is null || _strip.Started ) throw new Exception( "Start each editor strip once: top or bottom." );
			_strip.Started = true;
			return;
		}
		if ( _strip is null ) throw new Exception( "Call editor.strip first." );
		var keyed = name == "editor.key";
		var index = keyed ? 1 : 0;
		_strip.Put( name.Substring( 7 ), keyed ? Caption( args[0].Text ) : "", args.Count > index ? args[index].Text : "",
			args.Count > index + 1 ? args[index + 1].Text : "normal", _tools.Draft.Tint );
	}

	public override SBValue Call( string name, List<SBValue> args, Dictionary<string, SBValue> named )
	{
		if ( name.StartsWith( "text." ) ) return SBDataText.Call( name, args );
		if ( name.StartsWith( "math." ) ) return SBMath.Call( name, args );
		var draft = _tools.Draft;
		switch ( name )
		{
			case "editor.name": return SBDataValue.Text( _tools.Name );
			case "editor.color": return SBDataValue.Text( SuperuserColours.Hex( draft.Tint ) );
			case "editor.world": return SBDataValue.Bool( _playing );
			case "editor.details": return SBDataValue.Bool( _details );
			case "editor.primary": return SBDataValue.Text( _world.Action );
			case "editor.secondary": return SBDataValue.Text( _world.Secondary );
			case "editor.phase": return SBDataValue.Text( !draft.Closed ? "placing" : _playing && _world.AdjustingHeight ? "height" : "editing" );
			case "editor.kind": return SBDataValue.Text( draft.Kind );
			case "editor.count": return SBDataValue.Int( draft.Count );
			case "editor.point":
				var i = SuperuserArgumentParser.ReadInteger( args[0].Text );
				return SBDataValue.Text( i < 0 || i >= draft.Count ? "" : SBShapeDraft.Point( draft.Points[(int)i] ) );
			case "editor.shape": return SBDataValue.Text( _volume ??= draft.Encode() );
			case "editor.floor": return SBDataValue.Number( draft.Floor );
			case "editor.ceiling": return SBDataValue.Number( draft.Ceiling );
			case "editor.height": return SBDataValue.Number( draft.Ceiling - draft.Floor );
			case "editor.width": return SBDataValue.Number( draft.High.x - draft.Low.x );
			case "editor.length": return SBDataValue.Number( draft.High.y - draft.Low.y );
			case "editor.dragging": return SBDataValue.Bool( _tools.Dragging );
			case "editor.closed": return SBDataValue.Bool( draft.Closed );
			case "editor.canClose": return SBDataValue.Bool( draft.CanClose );
			case "editor.canSave": return SBDataValue.Bool( _tools.CanSave );
			case "editor.canUndo": return SBDataValue.Bool( _tools.CanUndo );
			case "editor.canRedo": return SBDataValue.Bool( _tools.CanRedo );
			case "editor.noclip": return SBDataValue.Bool( _noclip );
			case "editor.snap": return SBDataValue.Int( _snap < 0 ? _tools.Grid : _snap );
			case "editor.setSnap":
				var step = SuperuserArgumentParser.ReadInteger( args[0].Text );
				if ( step != 0 && step != 16 && step != 32 && step != 64 ) throw new Exception( "Snap must be 0, 16, 32 or 64." );
				_snap = (int)step;
				return null;
			case "editor.bind": Bind( args[0].Text, args[1].Text ); return null;
			case "editor.get": return SBDataValue.Text( _values.ContainsKey( args[0].Text ) ? _values[args[0].Text] : "" );
			case "editor.set":
				var key = args[0].Text;
				if ( !SBParser.IsId( key ) || args[1].Text.Length > 128 || !_values.ContainsKey( key ) && _values.Count >= 16 ) throw new Exception( "Invalid editor session value." );
				_values[key] = args[1].Text;
				_revision = -1;
				return null;
			case "editor.strip": case "editor.divider": case "editor.swatch": case "editor.label": case "editor.key":
				DrawItem( name, args );
				return null;
		}
		throw new Exception( "Not an editor operation." );
	}
}
