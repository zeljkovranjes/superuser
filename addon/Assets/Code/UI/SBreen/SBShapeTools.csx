/// <summary>One local edit history for map, world and exact controls. Nothing is networked until the owning form saves.</summary>
public sealed class SBShapeTools
{
	public SBShapeDraft Draft;
	public SBShapeView View = new SBShapeView();
	public List<SBShapeDraft> Others = new List<SBShapeDraft>();
	public bool ShowOthers;
	public int Grid = 16;
	public int Revision;
	public string Notice = "";
	public string Name;
	public int Handle = SBShapeDraft.None;
	public bool Dragging => _start is not null;
	public bool CanUndo => _history.Count > 0;
	public bool CanRedo => _future.Count > 0 && !Dragging;
	public bool CanSave => Draft.Closed && !Dragging && SBRecordSchema.ShortText( Name.Trim() );
	public System.Action<string, SBValue> Notify;
	List<SBShapeDraft> _history = new List<SBShapeDraft>();
	List<SBShapeDraft> _future = new List<SBShapeDraft>();
	SBShapeDraft _start;
	float _lastClick = -1f;
	float _wheelAt = -1f;

	void Signal( string name )
	{
		if ( Notify is not null ) Notify( name, null );
	}

	public void SetGrid( int grid )
	{
		if ( Grid == grid ) return;
		Grid = grid;
		Changed();
		Signal( "editor.snapChanged" );
	}

	public void Changed()
	{
		Revision++;
		Notice = "";
	}

	public void Warn( string text )
	{
		Notice = text;
		Revision++;
	}

	SBShapeDraft Remember()
	{
		_lastClick = -1f;
		_wheelAt = -1f;
		var copy = new SBShapeDraft();
		copy.Copy( Draft );
		_history.Add( copy );
		return copy;
	}

	// Only accepted edits start a new branch. A rejected polygon or a zero-distance drag keeps redo available.
	void Commit()
	{
		if ( _history.Count > 64 ) _history.RemoveAt( 0 );
		_future.Clear();
		Changed();
	}

	void Restore( List<SBShapeDraft> from, List<SBShapeDraft> to )
	{
		_lastClick = -1f;
		_wheelAt = -1f;
		if ( to is not null ) to.Add( Draft );
		var previous = from[from.Count - 1];
		from.RemoveAt( from.Count - 1 );
		previous.Tint = Draft.Tint;
		Draft = previous;
		_start = null;
		Handle = SBShapeDraft.None;
		Changed();
	}

	public void Undo()
	{
		if ( !CanUndo ) return;
		Restore( _history, Dragging ? null : _future );
		Signal( "editor.undo" );
	}

	public void Redo()
	{
		if ( !CanRedo ) return;
		Restore( _future, _history );
		Signal( "editor.redo" );
	}

	public void RemovePoint( int index )
	{
		if ( Dragging || index < 0 || index >= Draft.Count || Draft.Kind == "sphere" ) return;
		Remember();
		if ( Draft.Kind == "box" && Draft.Closed )
		{
			// A box is defined by a diagonal. Keep the opposite point for redrawing.
			var opposite = Draft.Points[(index + 2) % 4];
			Draft.Points.Clear();
			Draft.Points.Add( opposite );
		}
		else Draft.Points.RemoveAt( index );
		if ( Draft.Count < 3 ) Draft.Closed = false;
		Draft.Measure();
		if ( Check() && Notify is not null ) Notify( "editor.remove", SBDataValue.Int( index ) );
	}

	public void Tool( string id )
	{
		if ( id == "move" )
		{
			if ( !Draft.Closed ) Close();
			return;
		}
		if ( id == Draft.Tool && Draft.Count == 0 ) return;
		Remember();
		Draft.Points.Clear();
		Draft.Kind = id;
		Draft.Closed = false;
		Draft.Measure();
		Commit();
		Signal( "editor.tool" );
	}

	public void Close()
	{
		if ( !Draft.CanClose ) { Warn( "Finish the footprint first." ); return; }
		Remember();
		Draft.Closed = true;
		if ( Check() ) Signal( "editor.close" );
	}

	public void Place( Vector3 point, bool first )
	{
		var p = SBShapeDraft.SnapXY( point, Grid );
		var n = Draft.Count;
		if ( Draft.Closed ) return;
		if ( Draft.CanClose && (first || (RealTime.Now - _lastClick < 0.32f && (Draft.Points[n - 1] - p).WithZ( 0f ).Length < Math.Max( 4, Grid ))) ) { Close(); return; }
		if ( n == SBGeometry.MaxPoints ) { Warn( "Vertex limit reached. Click the first point to close." ); return; }
		if ( SBShapeDraft.Point( p ) == "" ) { Warn( "Outside the coordinate range." ); return; }
		if ( n > 0 && Draft.Kind == "box" && (p.x == Draft.Points[0].x || p.y == Draft.Points[0].y) ) { Warn( "Choose a diagonally opposite corner." ); return; }
		for ( int i = 0; i < n; i++ )
		{
			if ( p.x != Draft.Points[i].x || p.y != Draft.Points[i].y ) continue;
			if ( i == 0 && Draft.CanClose ) Close();
			else Warn( "That point already exists." );
			return;
		}
		Remember();
		Draft.Place( p );
		_lastClick = RealTime.Now;
		if ( !Check() ) return;
		if ( Notify is not null ) Notify( "editor.place", SBDataValue.Text( SBShapeDraft.Point( p ) ) );
		if ( Draft.Closed ) Signal( "editor.close" );
	}

	bool Check()
	{
		if ( Draft.Closed && Draft.Encode() == "" )
		{
			Restore( _history, null );
			Warn( "Invalid bounds. Check for crossing edges or out-of-range coordinates." );
			return false;
		}
		Commit();
		return true;
	}

	public void Grab( int handle )
	{
		if ( Dragging || handle == SBShapeDraft.None ) return;
		Handle = handle;
		_start = Remember();
	}

	public void Drag( Vector3 delta )
	{
		if ( !Dragging ) return;
		if ( delta.Length < 0.01f ) Draft.Copy( _start );
		else Draft.Drag( _start, Handle, delta, Grid );
		Changed();
		if ( Notify is not null ) Notify( "editor.drag", SBDataValue.Int( Handle ) );
	}

	public void Release()
	{
		if ( !Dragging ) return;
		var unchanged = _start.Floor == Draft.Floor && _start.Ceiling == Draft.Ceiling && _start.Count == Draft.Count;
		for ( int i = 0; unchanged && i < Draft.Count; i++ ) unchanged = Draft.Points[i] == _start.Points[i];
		_start = null;
		Handle = SBShapeDraft.None;
		if ( unchanged ) Restore( _history, null );
		else Check();
		Signal( "editor.release" );
	}

	public bool SetLevels( float low, float high )
	{
		if ( !float.IsFinite( low ) || !float.IsFinite( high ) || low < -99999.99f || high > 99999.99f || Math.Round( (double)low * 100 ) >= Math.Round( (double)high * 100 ) )
		{
			Warn( "Use valid elevations with Z-Min below Z-Max." );
			return false;
		}
		if ( low == Draft.Floor && high == Draft.Ceiling ) return true;
		if ( !Dragging ) Remember();
		Draft.Levels( low, high );
		if ( Dragging )
		{
			Changed();
			if ( Notify is not null ) Notify( "editor.drag", SBDataValue.Int( Handle ) );
		}
		else if ( !Check() ) return false;
		Signal( "editor.elevation" );
		return true;
	}

	public void Wheel( float step )
	{
		var h = Draft.Ceiling + step * (Grid == 0 ? 4 : Grid);
		if ( Draft.Floor + 1f > 99999.99f ) { Warn( "Lower Z-Min before extending the height." ); return; }
		h = Math.Clamp( h, Draft.Floor + 1f, 99999.99f );
		if ( Draft.Ceiling == h ) return;
		if ( RealTime.Now - _wheelAt >= 0.4f ) Remember();
		_wheelAt = RealTime.Now;
		Draft.Levels( Draft.Floor, h );
		Commit();
		Signal( "editor.elevation" );
	}

	public void Preset( bool sky )
	{
		if ( !View.Ready || Draft.Count == 0 ) { Warn( "Place a corner on the map first." ); return; }
		if ( sky )
		{
			SetLevels( Draft.Floor, MathF.Min( 99999.99f, MathF.Max( View.Bounds.Maxs.z, Draft.Floor + 1f ) ) );
			return;
		}
		var floor = 100000f;
		// Probe each corner and the centre; ignore overhanging roofs when working inside buildings.
		for ( int i = 0; i <= Draft.Count; i++ )
		{
			var p = i == Draft.Count ? Draft.Center : Draft.Points[i];
			if ( i == Draft.Count && !Draft.Inside( p ) ) continue;
			var hit = View.StaticTrace.Ray( p.WithZ( Draft.Floor + 24f ), p.WithZ( View.Bounds.Mins.z - 64f ) ).Run();
			if ( hit.Hit && !hit.StartedSolid ) floor = MathF.Min( floor, hit.EndPosition.z );
		}
		if ( floor >= 100000f ) { Warn( "No floor beneath this footprint." ); return; }
		SetLevels( floor, MathF.Max( Draft.Ceiling, floor + 1f ) );
	}
}
