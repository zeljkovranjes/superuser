/// <summary>One mounted surface. The program and bounded state are shared, but each placement has its own tree.</summary>
public sealed class SBGuiRun : SBHost
{
	public SBGuiTree Tree = new SBGuiTree();
	public SBGuiState State;
	public SBGuiSurface Surface;
	public SBProgram Program;
	public string Subject = "";
	public bool Workbench;
	public SBDesignSession Designs;
	public SBFollowOptions Follow;
	public SBFollowProjection Projected;
	public SBGuiTemplates Templates;
	public SBGuiPlan Building;
	public bool Revoked;
	SBGuiBound _bound;
	SBGuiPlan _immediate;
	int _handler;
	bool _resuming, _drawing, _drawn;
	public SBPublicCell Input( string key ) => _reader?.Cell( Subject, key );
	public void Revoke() { Revoked = Dirty = true; _bound = null; }
	public Func<string, string> Projection;
	public string ReadValue( string key ) => _reader?.Value( Subject, key ) ?? "";
	SBDesign _design;
	int _documentRevision;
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
	public bool Drawing => _drawing;
	public bool Pending => Templates is not null ? !Templates.Waiting && (Dirty || _bound is null || _bound.Pending( this ))
		: _drawing || _drawn || Dirty || State.Revision != _revision || Designs is not null && Designs.Revision != _documentRevision;
	public bool Due( double now ) => !Closed && (Templates is not null ? Pending : _drawing || _drawn || now >= _soonest && (Pending || Surface.Fps > 0 && now >= _next));
	public bool TracksProjection => _bound is null || _bound.TracksProjection;
	public bool ProjectionChanged => _bound is not null && _bound.Moved( Projected );

	public SBGuiRun( SBProgram program, SBGuiSurface surface, SBGuiState state, SBHost reader )
	{
		Program = program;
		Surface = surface;
		State = state;
		_reader = reader;
	}

	public void Now( double now ) => _now = now;

	public bool Slice( long deadline )
	{
		if ( _render is null )
		{
			_render = SBVm.Display( false, true );
			_design = Building.Design;
			_event = "gui.render";
			Tree.Begin();
		}
		if ( !Handlers( deadline ) ) return false;
		Tree.Finish();
		_event = null;
		return true;
	}

	bool Handlers( long deadline )
	{
		while ( _handler < Program.Events.Count )
		{
			var handler = Program.Events[_handler];
			if ( handler.Name != "gui.render" ) { _handler++; continue; }
			if ( !_resuming )
			{
				_locals.Clear();
				if ( handler.Args.Count > 0 ) _locals[handler.Args[0].Name] = SBDataValue.Text( Surface.Id );
			}
			var before = _render.Used;
			_resuming = !_render.DisplaySlice( handler, _locals, this, deadline );
			TotalSteps += _render.Used - before;
			if ( _resuming ) return false;
			_handler++;
			if ( _handler < Program.Events.Count && DateTime.UtcNow.Ticks >= deadline ) return false;
		}
		return true;
	}

	// An event never meets a half drawn page. Finish it first; the next redraw shows it.
	public void Settle()
	{
		if ( _drawing ) _drawn = Render( _now );
	}

	/// <summary>A studio page may stop at the deadline (0: none) and go on with the next call. The rest draws in one go.</summary>
	public bool Render( double now, long deadline = 0 )
	{
		if ( _drawn ) { _drawn = false; return true; }
		if ( !Due( now ) ) return false;
		if ( Templates is not null )
		{
			Steps = Allocated = 0;
			_bound ??= new SBGuiBound();
			if ( !_bound.Draw( this, now ) ) return false;
			Renders++;
			return true;
		}
		if ( !_drawing ) Start( now );
		try
		{
			if ( Workbench )
			{
				_event = "gui.render";
				var done = false;
				try { done = Handlers( deadline == 0 ? long.MaxValue : deadline ); }
				catch ( Exception error ) { throw new Exception( Surface.Id + " / gui.render: " + _render.Where + error.Message ); }
				finally
				{
					_event = null;
					Steps = _render.Used;
					Allocated = _render.Allocated;
				}
				if ( !done ) return false;
			}
			else Fire( "gui.render", SBDataValue.Text( Surface.Id ) );
			if ( _immediate is not null )
			{
				var slots = new SBGuiSlots( this, _immediate );
				slots.Refresh( this );
				SBGuiBound.Apply( Tree, slots );
			}
			Tree.Finish();
		}
		catch ( Exception error )
		{
			_drawing = false;
			_render = null;
			Effects.Clear();
			Closed = true;
			if ( !Tree.PreviewError( error.Message ) ) throw;
			Closed = false;
		}
		_drawing = false;
		_render = null;
		Revoked = false;
		Renders++;
		return true;
	}

	void Start( double now )
	{
		var tick = Surface.Fps > 0 && now >= _next;
		_soonest = now + 1.0 / 30.0;
		_render = SBVm.Display( Workbench, Designs is not null );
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
		_design = Designs?.Find( "", Workbench );
		Tree.Workbench = Workbench;
		Tree.Begin();
		_immediate = null;
		_handler = 0;
		_resuming = _acted = Gesture = false;
		_drawing = true;
		// Taken before drawing: whatever changes from here on asks for another redraw.
		_revision = State.Revision;
		_documentRevision = Designs?.Revision ?? 0;
		Dirty = false;
	}

	public void Fire( string name, SBValue a, SBValue b = null, SBValue c = null, SBValue d = null )
	{
		if ( Closed || Templates is not null || !SBGuiCatalog.ClientEvent( name ) || _event is not null ) return;
		if ( Workbench ) Settle();
		_event = name;
		_acted = false;
		Gesture = SBGuiInteraction.Direct( name, b?.Text ?? "" ) || name == "gui.open" && GestureOpen;
		if ( name == "gui.open" ) GestureOpen = false;
		if ( Workbench && (Gesture || name == "gui.drag") ) Designs?.Begin();
		SBVm vm = _render;
		var before = vm is null ? 0 : vm.Used;
		var ok = false;
		try
		{
			foreach ( var handler in Program.Events )
			{
				if ( handler.Name != name ) continue;
				vm ??= SBVm.Display( Workbench, false );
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
		if ( Building is not null && SBGuiTemplateCheck.Unsafe( name ) )
			throw new Exception( "Use bindings, not live reads, controls or effects, in a display template." );
		if ( name.StartsWith( "sync." ) || name.StartsWith( "local." ) ) return _reader.Call( name, args, named );
		var first = args.Count > 0 ? args[0].Text : "";
		switch ( name )
		{
			case "gui.schema": case "gui.preset": case "gui.gate": case "gui.template": break; // Collected by the compiler.
			case "gui.bind": case "gui.showIf": case "gui.tint": case "gui.flip": case "gui.shift":
				if ( Building is null ) _immediate ??= new SBGuiPlan();
				(Building ?? _immediate).Link( Tree, name, args, named );
				break;
			case "gui.route":
				if ( Building is null || Designs is null ) throw new Exception( "Use routes in a document template." );
				Building.Route( args );
				break;
			case "gui.project": return SBDataValue.Text( Projection?.Invoke( first ) ?? "" );
			case "gui.follow": Follow = SBFollowOptions.Read( args, named ); break;
			case "gui.value": return SBDataValue.Text( SBGuiBinding.Value( this, first ) );
			case "gui.format": return SBDataValue.Text( SBGuiBinding.Format( this, args, named ) );
			case "gui.use": _design = Designs?.Find( first, Workbench ); break;
			case "gui.read": case "gui.flag": case "gui.number":
				var doc = args.Count == 1 && _event == "gui.render" ? _design : Designs?.Find( args.Count > 1 ? args[1].Text : "", Workbench );
				var field = doc?.Get( first ) ?? "";
				if ( name == "gui.flag" ) return SBDataValue.Bool( field == "true" );
				if ( name == "gui.number" ) return SBDataValue.Number( SuperuserArgumentParser.IsNumber( field ) ? SuperuserArgumentParser.ReadNumber( field ) : 0 );
				return SBDataValue.Text( field );
			case "gui.title":
				if ( !Workbench ) return SBDataValue.Text( "" );
				var lookup = args[1].Text;
				if ( first == "role" )
				{
					var choices = Designs?.Choices;
					var index = choices is null ? -1 : choices.Roles.IndexOf( lookup );
					return SBDataValue.Text( index < 0 ? "" : choices.Titles[index] );
				}
				return SBDataValue.Text( _reader?.Title( first, lookup ) ?? "" );
			case "gui.info": return SBDataValue.Text( Workbench ? Designs?.Info( first ) ?? "" : "" );
			case "gui.edit":
				if ( Workbench && (Gesture || _event == "gui.drag") ) Designs?.Edit( first, args.Count > 1 ? args[1].Text : "", args.Count > 2 ? args[2].Text : "" );
				break;
			case "gui.css":
				Tree.Last().Paint( first, args.Count > 1 ? args[1].Text : "", _design, Designs?.Revision ?? 0 );
				break;
			case "gui.grip":
				if ( !Workbench ) break;
				if ( first.Length == 0 || first.Length > 58 ) throw new Exception( "Invalid grip id." );
				Tree.Last().Grip = first;
				Tree.Last().Resize = args.Count > 1 && args[1].Text == "true";
				break;
			case "gui.portrait":
				Tree.Add( Program.Gui, name, args, named );
				Tree.Last().Text = Subject;
				break;
			case "gui.get": return SBDataValue.Text( _subject is not null && _subject.Contains( first ) ? _subject.Get( first ) : State.Get( first ) );
			case "gui.set":
				if ( _event == "gui.subject" )
				{
					_subject ??= new SBGuiState();
					_subject.Set( first, args[1].Text );
				}
				else State.Set( first, args[1].Text );
				break;
			case "gui.focus": if ( Gesture && !Workbench ) Focus = first; break;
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
		if ( node.Kind == "gui.region" || node.Kind == "gui.field" ) throw new Exception( "Only preview items can be animated." );
		node.Frames = names;
		node.Seconds = seconds;
		node.Start = _now;
	}
}
