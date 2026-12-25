/// <summary>One viewer and one read-only snapshot. Commands are consumed after the VM exits, never during dispatch.</summary>
public sealed class SBPreviewRun : SBHost
{
	SBArchiveSnapshot _data;
	SBHandler _frame, _stream, _point;
	Dictionary<string, SBValue> _locals = new Dictionary<string, SBValue>();
	Dictionary<string, string> _state = new Dictionary<string, string>();
	int _size, _steps, _memory;
	bool _opened, _closing, _each;
	string _current, _prefix;
	bool _inFrame;
	double _start, _end;
	public bool Closed => _data is null;
	public SBArchiveSnapshot Data => _data;
	/// <summary>Set by the surface that draws one.</summary>
	public SBPreviewWorld World;
	public HashSet<string> Keys = new HashSet<string>();
	HashSet<string> _pressed = new HashSet<string>();
	Dictionary<long, SBValue> _clocks = new Dictionary<long, SBValue>();
	Dictionary<string, List<SBPreviewDraw>> _tracks = new Dictionary<string, List<SBPreviewDraw>>();
	int _rows, _cached;
	public double DragX, DragY, Wheel;
	public List<SBPreviewDraw> Draws = new List<SBPreviewDraw>();

	public SBPreviewRun( SBProgram program, SBArchiveSnapshot data )
	{
		_data = data;
		foreach ( var handler in program.Events )
		{
			if ( handler.Name == "preview.frame" ) _frame = handler;
			if ( handler.Name == "preview.stream" ) _stream = handler;
			if ( handler.Name == "preview.point" ) _point = handler;
		}
	}

	public void Close()
	{
		_data = null;
		_frame = null;
		_stream = null;
		_point = null;
		_current = null;
		_state.Clear();
		_locals.Clear();
		Draws.Clear();
		Keys.Clear();
		_pressed.Clear();
		_clocks.Clear();
		_tracks.Clear();
	}

	// Only the focused panel can deliver a press. Never pass through arbitrary key names.
	public bool Press( string key )
	{
		if ( Closed || key != "h" && key != "space" && key != "left" && key != "right" && key != "1" && key != "2" && key != "3" ) return false;
		if ( _opened ) _pressed.Add( key );
		return true;
	}

	SBValue Clock( double seconds )
	{
		var ticks = SBPreviewDraw.Tenths( seconds );
		if ( _clocks.ContainsKey( ticks ) ) return _clocks[ticks];
		if ( _clocks.Count >= 128 ) _clocks.Clear();
		var value = SBDataValue.Text( SBPreviewDraw.Clock( ticks ) );
		_clocks[ticks] = value;
		return value;
	}

	// Packed streams are immutable. Cache only a bounded page and never charge a playback frame
	// for point callbacks or decoding rows that already have a marker.
	void Markers( string key )
	{
		if ( _rows >= 128 ) return;
		var source = _data.Stream( key );
		if ( source is null ) return;
		var count = Math.Min( 128 - _rows, source.Count );
		_rows += count;
		var needed = count - (_tracks.ContainsKey( key ) ? _tracks[key].Count : 0);
		if ( _cached + needed > 128 ) { _tracks.Clear(); _cached = 0; }
		if ( !_tracks.ContainsKey( key ) ) _tracks[key] = new List<SBPreviewDraw>();
		var markers = _tracks[key];
		while ( markers.Count < count )
		{
			markers.Add( SBPreviewDraw.Marker( source, markers.Count, _data.Entry.Start ) );
			_cached++;
		}
		for ( int i = 0; i < count; i++ )
		{
			if ( markers[i] is null ) continue;
			if ( Draws.Count >= 1024 ) throw new Exception( "Preview draw limit exceeded." );
			Draws.Add( markers[i] );
		}
	}

	void Run( SBHandler handler, SBValue a, SBValue b = null, SBValue c = null )
	{
		_locals.Clear();
		if ( handler.Args.Count > 0 ) _locals[handler.Args[0].Name] = a;
		if ( handler.Args.Count > 1 ) _locals[handler.Args[1].Name] = b;
		if ( handler.Args.Count > 2 ) _locals[handler.Args[2].Name] = c;
		var vm = new SBVm();
		vm.Execute( handler, _locals, this );
		_steps -= vm.Used;
		_memory -= vm.Allocated;
		if ( _steps < 0 || _memory < 0 ) throw new Exception( "Preview frame budget exceeded." );
	}

	public bool Frame( double delta, string action, double value )
	{
		if ( Closed ) return false;
		if ( _frame is null ) { Close(); return false; }
		_steps = 65536;
		_rows = 0;
		_memory = 2097152;
		Draws.Clear();
		var complete = false;
		try
		{
			_prefix = "";
			_inFrame = true;
			Run( _frame, SBDataValue.Number( _opened ? delta : 0 ), SBDataValue.Text( _opened ? action : "open" ), SBDataValue.Number( _opened ? value : 0 ) );
			_inFrame = false;
			_opened = true;
			var remaining = 128;
			var streams = 128;
			for ( int pass = 0; pass < (_prefix == "" ? 1 : 2); pass++ )
			for ( int i = 0; !_closing && _stream is not null && i < _data.Streams.Count && streams > 0; i++ )
			{
				var stream = _data.Streams[i];
				if ( _prefix != "" && stream.Key.StartsWith( _prefix ) != (pass == 0) ) continue;
				streams--;
				var key = SBDataValue.Text( stream.Key );
				_current = stream.Key;
				_each = false;
				Run( _stream, key );
				_current = null;
				if ( !_each || _point is null || _end < _start || remaining == 0 || _closing ) continue;
				var last = stream.Index( _end );
				for ( int j = last; !_closing && j >= 0 && j > last - 32 && remaining > 0 && stream.Time( j ) >= _start; j-- )
				{
					Run( _point, key, SBDataValue.Int( j ) );
					remaining--;
				}
			}
			complete = !_closing;
			return complete;
		}
		finally
		{
			_pressed.Clear();
			if ( !complete ) Close();
		}
	}

	public override SBValue Call( string name, List<SBValue> args, Dictionary<string, SBValue> named )
	{
		if ( Closed || !SBPreviewCatalog.Allows( name ) ) throw new Exception( "Not available in a preview." );
		if ( name.StartsWith( "text." ) ) return SBDataText.Call( name, args );
		if ( name.StartsWith( "math." ) ) return SBMath.Call( name, args );
		if ( name.StartsWith( "space." ) ) return SBSpaceValues.Call( name, args );
		if ( name.StartsWith( "archive." ) ) return _data.Call( name, args );
		switch ( name )
		{
			case "preview.order":
				if ( !_inFrame ) throw new Exception( "Order streams only in preview.frame." );
				_prefix = args[0].Text;
				return null;
			case "preview.each":
				if ( args[0].Text != _current ) throw new Exception( "Request points only from the current stream." );
				_start = SuperuserArgumentParser.ReadNumber( args[1].Text );
				_end = SuperuserArgumentParser.ReadNumber( args[2].Text );
				_each = true;
				return null;
			case "preview.close": _closing = true; return null;
			case "preview.key": return SBDataValue.Bool( Keys.Contains( args[0].Text ) );
			case "preview.pressed": return SBDataValue.Bool( _pressed.Contains( args[0].Text ) );
			case "preview.clock": return Clock( SuperuserArgumentParser.ReadNumber( args[0].Text ) );
			case "preview.marks": Markers( args[0].Text ); return null;
			case "preview.card":
				// The local UI may resolve only the authorized snapshot's own avatar, never a script-supplied URL or identity.
				if ( args[2].Text != _data.Entry.Target || !SuperuserSteamId.IsValid( args[2].Text ) ) args[2] = SBDataValue.Text( "" );
				break;
			case "preview.dragX": return SBDataValue.Number( DragX );
			case "preview.dragY": return SBDataValue.Number( DragY );
			case "preview.clear":
				var from = SBGeometry.Single( args[0].Text );
				var to = SBGeometry.Single( args[1].Text );
				if ( from is null || to is null || World is null ) return SBDataValue.Text( to is null ? "" : args[1].Text );
				var part = Math.Clamp( World.Reach( from, to ), 0, 1 );
				return SBDataValue.Text( SBGeometry.Point( from.X( 0 ) + (to.X( 0 ) - from.X( 0 )) * part, from.Y( 0 ) + (to.Y( 0 ) - from.Y( 0 )) * part, from.Z( 0 ) + (to.Z( 0 ) - from.Z( 0 )) * part ) );
			case "preview.wheel": return SBDataValue.Number( Wheel );
			case "preview.get": return SBDataValue.Text( _state.ContainsKey( args[0].Text ) ? _state[args[0].Text] : "" );
			case "preview.set":
				var key = args[0].Text;
				var value = args[1].Text;
				var exists = _state.ContainsKey( key );
				_size += value.Length + (exists ? -_state[key].Length : key.Length);
				if ( key.Length == 0 || key.Length > 96 || !exists && _state.Count >= 256 || _size > 32768 ) throw new Exception( "Preview state limit exceeded." );
				_state[key] = value;
				return null;
			case "preview.alpha":
				var color = SuperuserPrefixColor.ParseHex( args[0].Text );
				var alpha = SuperuserArgumentParser.ReadNumber( args[1].Text );
				return SBDataValue.Text( color < 0 ? "" : SuperuserPrefixColor.ToHex( SuperuserPrefixColor.WithAlpha( color, alpha ) ) );
		}
		if ( Draws.Count >= 1024 ) throw new Exception( "Preview draw limit exceeded." );
		Draws.Add( new SBPreviewDraw { Name = name, Args = args } );
		return null;
	}
}
