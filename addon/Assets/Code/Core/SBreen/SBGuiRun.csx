/// <summary>One mounted surface. The program and bounded state are shared, but each placement has its own tree.</summary>
public sealed class SBGuiRun : SBHost
{
	public SBGuiTree Tree = new SBGuiTree();
	public SBGuiState State;
	public SBGuiSurface Surface;
	public SBProgram Program;
	public string Subject = "";
	public bool Dirty = true;
	public bool Closed;
	public int Renders, Steps, Allocated;
	public List<SBGuiEffect> Effects = new List<SBGuiEffect>();
	public string Focus;
	SBHost _reader;
	Dictionary<string, SBValue> _locals = new Dictionary<string, SBValue>();
	int _revision;
	double _last, _next, _now;
	string _event, _submitted;
	bool _acted;
	SBGuiState _subject;
	SBVm _render;
	double _soonest;
	public bool GestureOpen;
	public bool Gesture;
	public int TotalSteps;
	public bool Pending => Dirty || State.Revision != _revision;
	public bool Due( double now ) => !Closed && now >= _soonest && (Pending || Surface.Fps > 0 && now >= _next);

	public SBGuiRun( SBProgram program, SBGuiSurface surface, SBGuiState state, SBHost reader )
	{
		Program = program;
		Surface = surface;
		State = state;
		_reader = reader;
	}

	public void Now( double now ) => _now = now;

	public bool Render( double now )
	{
		if ( !Due( now ) ) return false;
		var tick = Surface.Fps > 0 && now >= _next;
		_soonest = now + 1.0 / 30.0;
		_render = new SBVm();
		_now = now;
		Steps = 0;
		Allocated = 0;
		var id = SBDataValue.Text( Surface.Id );
		if ( tick )
		{
			Fire( "gui.tick", id, SBDataValue.Number( _last == 0 ? 0 : Math.Clamp( now - _last, 0.0, 1.0 ) ) );
			_last = now;
			_next = now + 1.0 / Surface.Fps;
		}
		if ( Subject != "" ) Fire( "gui.subject", id, new SBValue( "player", Subject ) );
		Tree.Begin();
		Fire( "gui.render", id );
		try { Tree.Finish(); }
		catch ( Exception ) { Closed = true; Effects.Clear(); throw; }
		_render = null;
		_revision = State.Revision;
		Dirty = false;
		Renders++;
		return true;
	}

	public void Fire( string name, SBValue a, SBValue b = null, SBValue c = null, SBValue d = null )
	{
		if ( Closed || !SBGuiCatalog.ClientEvent( name ) || _event is not null ) return;
		_event = name;
		_acted = false;
		Gesture = SBGuiInteraction.Direct( name, b?.Text ?? "" ) || name == "gui.open" && GestureOpen;
		if ( name == "gui.open" ) GestureOpen = false;
		SBVm vm = _render;
		var before = vm is null ? 0 : vm.Used;
		var ok = false;
		try
		{
			foreach ( var handler in Program.Events )
			{
				if ( handler.Name != name ) continue;
				vm ??= new SBVm();
				_locals.Clear();
				if ( handler.Args.Count > 0 ) _locals[handler.Args[0].Name] = a;
				if ( handler.Args.Count > 1 ) _locals[handler.Args[1].Name] = b;
				if ( handler.Args.Count > 2 ) _locals[handler.Args[2].Name] = c;
				if ( handler.Args.Count > 3 ) _locals[handler.Args[3].Name] = d;
				vm.Execute( handler, _locals, this );
			}
			if ( vm is not null )
			{
				TotalSteps += vm.Used - before;
				if ( _render is not null ) { Steps = vm.Used; Allocated = vm.Allocated; }
			}
			ok = true;
		}
		catch ( Exception error )
		{
			throw new Exception( Surface.Id + " / " + name + ": " + error.Message );
		}
		finally
		{
			_event = null;
			_submitted = null;
			if ( !ok ) { Effects.Clear(); Closed = true; }
		}
	}

	public bool Submit( string id, string text )
	{
		if ( Closed || !Tree.Nodes.ContainsKey( id ) ) return false;
		var entry = Tree.Nodes[id];
		if ( entry.Kind != "gui.entry" || !entry.Focused || text != entry.Draft || text.Length > 1024 ) return false;
		_submitted = text;
		Fire( "gui.submit", SBDataValue.Text( Surface.Id ), SBDataValue.Text( id ), SBDataValue.Text( text ) );
		entry.Draft = null;
		Dirty = true;
		return true;
	}

	public override SBValue Call( string name, List<SBValue> args, Dictionary<string, SBValue> named )
	{
		if ( Closed || _event is null || !SBGuiCatalog.Allows( name, _event ) ) throw new Exception( "Not available in a GUI." );
		if ( name.StartsWith( "text." ) ) return SBDataText.Call( name, args );
		if ( name.StartsWith( "math." ) ) return SBMath.Call( name, args );
		if ( name.StartsWith( "space." ) ) return SBSpaceValues.Call( name, args );
		if ( name.StartsWith( "sync." ) || name.StartsWith( "local." ) ) return _reader.Call( name, args, named );
		var first = args.Count > 0 ? args[0].Text : "";
		switch ( name )
		{
			case "gui.get": return SBDataValue.Text( _subject is not null && _subject.Contains( first ) ? _subject.Get( first ) : State.Get( first ) );
			case "gui.set":
				if ( _event == "gui.subject" )
				{
					_subject ??= new SBGuiState();
					_subject.Set( first, args[1].Text );
				}
				else State.Set( first, args[1].Text );
				break;
			case "gui.focus": if ( Gesture ) Focus = first; break;
			case "gui.blur": Focus = ""; break;
			case "gui.animate": Animate( first, args[1].Text, SuperuserArgumentParser.ReadNumber( args[2].Text ) ); break;
			case "gui.refresh": case "gui.show": case "gui.hide":
				Queue( name, first == "" ? Surface.Id : first, "" );
				break;
			case "gui.sound":
				if ( Gesture && (first == "hover" || first == "click") ) Queue( name, first, "" );
				break;
			case "gui.send": Queue( name, first, SBGuiGrant.SingleLine( args[1].Text ) ); break;
			case "gui.run":
				if ( !Gesture ) break;
				if ( _acted ) throw new Exception( "Only one GUI action per gesture." );
				_acted = true;
				var tokens = new List<string>();
				for ( int i = 1; i < args.Count; i++ ) tokens.Add( args[i].Text );
				if ( SuperuserTokenizer.Validate( tokens ) is not null ) throw new Exception( "Invalid GUI command arguments." );
				Queue( name, first, SuperuserTokenizer.Join( tokens, 0 ) );
				break;
			case "gui.say":
				if ( _acted || _submitted is null || _submitted != first ) throw new Exception( "Only the submitted chat text may be sent." );
				if ( !SBChatText.CanQuote( first ) || SBChatText.Message( first, SBChatText.MaxText ) != first ) break;
				_acted = true;
				Queue( name, args.Count > 1 ? args[1].Text : "public", first );
				break;
			default: Tree.Add( Program.Gui, name, args, named ); break;
		}
		return null;
	}

	void Queue( string kind, string topic, string value )
	{
		if ( Effects.Count >= 16 || !SBGuiGrant.Payload( topic, value ) ) throw new Exception( "Invalid GUI effect or message limit exceeded." );
		Effects.Add( new SBGuiEffect { Kind = kind, Topic = topic, Value = value, Gesture = Gesture && _event != "gui.open" } );
	}

	void Animate( string id, string frames, double seconds )
	{
		if ( !Tree.Nodes.ContainsKey( id ) ) return;
		if ( seconds < 0.05 || seconds > 10 || frames.Length > 391 ) throw new Exception( "Invalid GUI animation duration or keyframes." );
		var names = frames.Split( ',' );
		if ( names.Length < 2 || names.Length > 8 ) throw new Exception( "Use 2–8 GUI keyframes." );
		foreach ( var key in names ) if ( !Program.Gui.Styles.ContainsKey( key ) ) throw new Exception( "Unknown GUI keyframe style." );
		var node = Tree.Nodes[id];
		node.Frames = names;
		node.Seconds = seconds;
		node.Start = _now;
	}
}
