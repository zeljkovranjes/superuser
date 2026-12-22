/// <summary>Per-module distance selection and retained panels. No display VM work in the placement loop.</summary>
public sealed class SBFollowSet
{
	public SBGuiApp App;
	public SBFollowScheduler Scheduler;
	public SBFollowRoster Roster;
	public SBFollowStyles Transforms = new SBFollowStyles();
	public int Frame;
	List<SBGuiSurface> _layers = new List<SBGuiSurface>();
	HashSet<SBFollowPlayer> _players = new HashSet<SBFollowPlayer>();
	List<SBFollowAnchor> _anchors = new List<SBFollowAnchor>();
	List<SBFollowAnchor> _mounted = new List<SBFollowAnchor>();
	SBFollowSelection _nearest = new SBFollowSelection();
	int _version = -1;
	public int Period;
	double _validate;
	Sandbox.UI.Panel _root;
	Sandbox.UI.Panel[] _planes = new Sandbox.UI.Panel[201];
	bool _sort = true;
	bool _scripted;

	public SBFollowSet( SBGuiApp app )
	{
		App = app;
		Scheduler = app.Client.Follows;
		Roster = Scheduler.Roster;
		foreach ( var spec in app.Program.Gui.Surfaces.Values )
		{
			if ( spec.Layer != "nameplate" || (spec.Bit & app.Mask) == 0 ) continue;
			_layers.Add( spec );
			if ( app.Templates is null || !app.Templates.Has( spec.Id ) ) _scripted = true;
		}
	}

	public bool Active( string surface )
	{
		if ( App.Failed || App.Blocked || App.Workbench ) return false;
		foreach ( var spec in _layers ) if ( surface == "" || spec.Id == surface ) return true;
		return false;
	}

	// A local stacking context preserves the surface's position relative to other HUD layers.
	Sandbox.UI.Panel Plane( Sandbox.UI.Panel root, int order )
	{
		var layer = order + 100;
		var plane = _planes[layer];
		if ( plane.IsValid() && !plane.IsDeleting && plane.Parent == root ) return plane;
		plane = root.AddChild<Sandbox.UI.Panel>();
		plane.Style.Position = PositionMode.Absolute;
		plane.Style.PointerEvents = PointerEvents.None;
		plane.Style.Width = Length.Percent( 100 );
		plane.Style.Height = Length.Percent( 100 );
		plane.Style.ZIndex = layer;
		_planes[layer] = plane;
		return plane;
	}

	public bool Ordered()
	{
		var previous = 0f;
		for ( int i = 0; i < _nearest.Count; i++ )
		{
			var item = _anchors[_nearest.Index[i]];
			if ( !item.Shown ) continue;
			if ( item.Distance < previous || item.Mount.Parent.Style.ZIndex != SBFollowSelection.Depth( i ) ) return false;
			previous = item.Distance;
		}
		return true;
	}

	public void Stop()
	{
		foreach ( var item in _anchors ) item.Reset();
		foreach ( var item in _mounted ) item.Remove();
		foreach ( var surface in _layers )
		{
			var layer = surface.Order + 100;
			var plane = _planes[layer];
			if ( plane.IsValid() && !plane.IsDeleting ) plane.Delete( true );
			_planes[layer] = null;
		}
		_nearest.Begin();
		_mounted.Clear();
		_anchors.Clear();
		_players.Clear();
		_version = -1;
		_root = null;
		Frame = 0;
	}

	public void Suspend()
	{
		if ( _anchors.Count == 0 ) return;
		if ( !Roster.Host.IsValid() ) { Stop(); return; }
		for ( int i = _mounted.Count - 1; i >= 0; i-- )
		{
			var item = _mounted[i];
			if ( !item.Actor.Current( Roster ) )
			{
				item.Remove();
				_mounted.RemoveAt( i );
			}
			else item.Hide();
		}
		if ( Frame == 0 ) return;
		Frame = 0;
		foreach ( var item in _anchors ) item.Reset();
		_sort = true;
	}

	void Sync()
	{
		_version = Roster.Version;
		_sort = true;
		for ( int i = _anchors.Count - 1; i >= 0; i-- )
		{
			var item = _anchors[i];
			var actor = item.Actor;
			if ( item.Projection.Keep( actor.Connected, actor.Active, actor.Hidden ) ) continue;
			item.Hide();
			if ( item.Mount is not null ) { item.Remove(); _mounted.Remove( item ); }
			_players.Remove( item.Actor );
			_anchors.RemoveAt( i );
		}
		foreach ( var actor in Roster.Players )
		{
			if ( !_players.Add( actor ) ) continue;
			foreach ( var layer in _layers ) _anchors.Add( new SBFollowAnchor { Set = this, Surface = layer, Actor = actor, Script = App.Templates is null || !App.Templates.Has( layer.Id ) } );
		}
	}

	public void Tick( Sandbox.UI.Panel root, double now )
	{
		// Only immediate-mode surfaces can receive input. Retire their invalid origins before dispatch.
		if ( _scripted )
		{
			var start = DateTime.UtcNow.Ticks;
			if ( !Roster.Prepare( Scheduler, App.Hub, now, true ) ) { Suspend(); return; }
			if ( _version != Roster.Version ) Sync();
			Scheduler.MoveTicks += DateTime.UtcNow.Ticks - start;
		}
		Frame = Scheduler.Frame;
		Scheduler.Queue( this );
	}

	public void Draw( Sandbox.UI.Panel root, double now )
	{
		var start = DateTime.UtcNow.Ticks;
		var sight = Scheduler.SightTicks;
		if ( !Roster.Prepare( Scheduler, App.Hub, now, false ) || !Roster.Sample( Scheduler, root ) ) { Suspend(); return; }
		if ( _version != Roster.Version ) Sync();
		var order = _sort;
		var moved = Roster.Changed;
		var delta = Time.Delta;
		var revision = App.State.Revision;
		var design = App.Designs?.Revision ?? 0;
		var publication = App.Templates?.Version ?? 0;
		for ( int i = 0; i < _anchors.Count; i++ )
		{
			var anchor = _anchors[i];
			if ( !moved && anchor.Actor.Changed ) moved = true;
			if ( anchor.Measure( (Frame + i) % 3 == 0, delta, revision, anchor.Script ? design : publication ) ) order = true;
		}
		var ranked = _nearest.Due( now, order, moved );
		if ( ranked && !order && !_nearest.Crowded )
		{
			// All candidates fit and most camera motion does not change the stacking order.
			ranked = false;
			var previous = 0f;
			for ( int i = 0; i < _nearest.Count; i++ )
			{
				var distance = _anchors[_nearest.Index[i]].Distance;
				if ( distance < previous ) { ranked = true; break; }
				previous = distance;
			}
		}
		if ( ranked )
		{
			_sort = false;
			_nearest.Begin();
			for ( int i = 0; i < _anchors.Count; i++ ) _anchors[i].Offer( _nearest, i );
			_nearest.Finish();
			for ( int i = 0; i < _nearest.Count; i++ ) _anchors[_nearest.Index[i]].Select( i );
		}
		// Roots are privately owned. Check the tree after a membership change or root replacement,
		// rather than visiting every retained panel twice on every camera frame.
		if ( ranked || root != _root || now >= _validate )
		{
			_root = root;
			_validate = now + 0.5;
			for ( int i = _mounted.Count - 1; i >= 0; i-- )
			{
				var item = _mounted[i];
				var parent = item.Mount.Parent;
				if ( !parent.IsValid() || parent.IsDeleting || !parent.Parent.IsValid() || parent.Parent.Parent != root || item.Mount.Run.Closed && item.Script )
				{
					item.Remove();
					_mounted.RemoveAt( i );
				}
				else if ( !item.Selected ) item.Hide();
			}
		}
		Period = SBFollowBudget.Period( _nearest.Count, Scheduler.Cadence );
		for ( int i = 0; i < _nearest.Count; i++ )
		{
			var anchor = _anchors[_nearest.Index[i]];
			anchor.Place( now, anchor.Script ? design : publication );
		}
		Scheduler.MoveTicks += DateTime.UtcNow.Ticks - start - (Scheduler.SightTicks - sight);
	}

	public void Attach( SBFollowAnchor item, Sandbox.UI.Panel root )
	{
		var available = -1;
		for ( int i = 0; i < _mounted.Count; i++ )
		{
			var old = _mounted[i];
			if ( old.Selected ) continue;
			available = i;
			if ( item.Script || item.Surface.Cursor || old.Surface != item.Surface || old.Mount.Run.Closed ) continue;
			item.Reuse( old );
			_mounted[i] = item;
			return;
		}
		if ( _mounted.Count == SBFollowOptions.Maximum )
		{
			_mounted[available].Remove();
			_mounted.RemoveAt( available );
		}
		item.Attach( Plane( root, item.Surface.Order ) );
		_mounted.Add( item );
	}
}
