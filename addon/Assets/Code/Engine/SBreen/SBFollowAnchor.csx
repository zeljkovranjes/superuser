/// <summary>Per-subject state survives distance culling, independently of which subjects currently own panels.</summary>
public sealed class SBFollowAnchor
{
	public SBFollowSet Set;
	public SBFollowPlayer Actor;
	public SBGuiSurface Surface;
	public SBGuiMount Mount;
	public SBFollowProjection Projection = new SBFollowProjection();
	public bool Selected, Drawing, Script, Withdrawn;
	public int Waiting;
	public float Distance;
	public bool Shown => _shown && Actor.Active && !_transform.EdgeOn;
	SBFollowOptions _options = new SBFollowOptions();
	bool _known, _ready, _visible, _shown, _probe, _pending, _move, _uniform, _steady, _retry, _tracks;
	bool _refresh = true;
	int _revision, _design, _counted, _depth;
	Vector3 _from, _point, _last;
	float _x, _y, _alpha;
	SBFollowTransform _transform;

	void Project()
	{
		var roster = Set.Roster;
		_point = Actor.Point( _options );
		var to = _point - roster.From;
		_probe = false;
		if ( !_pending && to.LengthSquared > _options.Far * _options.Far ) { Projection.Forget(); return; }
		Distance = to.Length;
		var ahead = Vector3.Dot( roster.Forward, to ) > 0f;
		var pixel = ahead ? roster.ScreenPoint( _point ) : Vector2.Zero;
		// Bootstrap only when the body is onscreen. A new design can change the point, self policy or range.
		if ( _pending && Distance <= 8192f + 900f )
		{
			_probe = Actor.Self || ahead && OnScreen( pixel );
			if ( !_probe )
			{
				var chest = Actor.Feet + (Actor.Head - Actor.Feet) * 0.72f;
				_probe = Vector3.Dot( roster.Forward, chest - roster.From ) > 0f && OnScreen( roster.ScreenPoint( chest ) );
			}
		}
		if ( !_options.Allows( Actor.Self, Actor.First, roster.Spectating, Actor.Aimed ) ) { Projection.Forget(); return; }
		Projection.Locate( pixel.x, pixel.y, roster.Width, roster.Height, Distance, ahead, Actor.Aimed, _options );
	}

	bool OnScreen( Vector2 pixel ) => pixel.x >= 0f && pixel.x < Set.Roster.Width && pixel.y >= 0f && pixel.y < Set.Roster.Height;

	public bool Measure( bool turn, float delta, int revision, int design )
	{
		if ( !Script && Mount is null && (!_known || design != _design) )
		{
			var uniform = Set.App.Templates.Uniform( Surface );
			if ( uniform is not null )
			{
				_options = uniform;
				_known = _uniform = _refresh = true;
				_design = design;
				Projection.Forget();
			}
		}
		var pending = !_known || !_visible && !_uniform && revision != _revision || design != _design || Mount is not null && Mount.Run.Dirty;
		var changed = _refresh || Actor.Changed || pending != _pending;
		var sort = _refresh || Mount is not null && Script && Mount.Run.Closed;
		var probe = _probe;
		if ( changed )
		{
			_pending = pending;
			_refresh = false;
			Project();
		}
		if ( Projection.Available )
		{
			var now = Set.Scheduler.Now;
			if ( now >= Projection.MustCheck ) Set.Scheduler.Sight( this );
			else if ( turn && now >= Projection.NextCheck )
			{
				var still = (Set.Roster.From - _from).LengthSquared < 1f && (_point - _last).LengthSquared < 1f;
				if ( Projection.Wants( true, still, now ) ) Set.Scheduler.Sight( this );
			}
		}
		_move = changed || Projection.Fading;
		_steady = (!_move || !_tracks) && !_retry && !pending && _revision == revision && Waiting == 0;
		if ( !_move ) return sort;
		var previous = _visible;
		if ( !Projection.Available || Projection.Fading || !_visible ) _visible = Projection.Step( _options, true, delta );
		return sort || previous != _visible || probe != _probe;
	}

	public void Trace()
	{
		_from = Set.Roster.From;
		_last = _point;
		var hit = Set.Roster.Trace.Ray( _from, _point ).Run();
		var clear = !hit.Hit && !hit.StartedSolid;
		if ( !Projection.Traced || clear != Projection.Clear ) _refresh = true;
		Projection.Sight( clear, Set.Scheduler.Now, Set.Frame );
		if ( clear || _options.Walls ) return;
		Projection.Step( _options, false, 0f );
		_visible = false;
		Conceal();
		Drawing = _probe;
	}

	public void Expire()
	{
		if ( !Projection.Expire( Set.Scheduler.Now, _options.Walls ) ) return;
		_refresh = true;
		if ( _options.Walls ) return;
		_visible = false;
		Drawing = false;
		Conceal();
	}

	public void Withdraw()
	{
		Withdrawn = true;
		Conceal();
	}

	public void Offer( SBFollowSelection nearest, int slot )
	{
		Selected = false;
		if ( _visible ) nearest.Offer( slot, Distance, Surface.Bit, _options.Limit );
		else if ( _probe ) nearest.Offer( slot, 10000f + Distance, 0, SBFollowOptions.Maximum );
	}

	public void Select( int rank )
	{
		Selected = true;
		Projection.Select( rank );
		var depth = SBFollowSelection.Depth( rank );
		if ( depth == _depth ) return;
		_depth = depth;
		if ( Mount is not null && Mount.Parent.IsValid() ) Mount.Parent.Style.ZIndex = depth;
	}

	public void Attach( Sandbox.UI.Panel root )
	{
		var holder = root.AddChild<Sandbox.UI.Panel>();
		holder.Style.Position = PositionMode.Absolute;
		holder.Style.PointerEvents = PointerEvents.None;
		holder.Style.Display = DisplayMode.None;
		holder.Style.ZIndex = _depth;
		holder.Style.TransformOriginX = Length.Pixels( 0 );
		holder.Style.TransformOriginY = Length.Pixels( 0 );
		_x = _y = _alpha = -1f;
		_transform = new SBFollowTransform( Set.Transforms );
		Mount = new SBGuiMount( Set.App, Surface, holder, Actor.Id );
		Mount.Follow = this;
		Mount.Run.Projected = Projection;
		if ( Script ) Mount.Run.Projection = key => Read( key );
		Set.App.Mounts.Add( Mount );
	}

	public void Reuse( SBFollowAnchor old )
	{
		Mount = old.Mount;
		if ( old._depth != _depth ) Mount.Parent.Style.ZIndex = _depth;
		_transform = old._transform;
		_x = _y = _alpha = -1f;
		old.Mount = null;
		old._transform = null;
		old._ready = false;
		old.Withdrawn = false;
		Mount.Follow = this;
		Mount.Wanted = true;
		if ( Mount.View.IsValid() ) Mount.View.Suspend();
		Projection.Bind( Mount.Run, Actor.Id );
	}

	void Settings()
	{
		var next = Mount.Run.Follow;
		if ( next is null || next == _options ) return;
		var moved = next.Point != _options.Point || next.X != _options.X || next.Y != _options.Y || next.Z != _options.Z;
		_options = next;
		_refresh = true;
		if ( moved ) Projection.Forget();
		Project();
		if ( !Projection.Available || !next.Walls && !Projection.Clear ) _visible = false;
	}

	string Read( string key )
	{
		if ( !Drawing || !Actor.Active ) return "";
		Settings();
		return Projection.Read( key );
	}

	public void Rendered( bool changed )
	{
		_retry = !changed && Mount.Run.Pending;
		if ( _retry ) return;
		Withdrawn = false;
		_tracks = !Script && Mount.Run.TracksProjection;
		Projection.Applied( Set.Frame, Set.Period, Set.Scheduler.Cadence, Set.Scheduler.Now );
		Settings();
		var version = Script ? Set.App.Designs?.Revision ?? 0 : Set.App.Templates.Version;
		if ( !_known || _design != version ) _uniform = !Script && Set.App.Templates.Uniform( Surface ) is not null;
		_known = true;
		_revision = Set.App.State.Revision;
		_design = version;
		_ready = Mount.Run.Tree.Ordered.Count > 0;
		if ( !_visible || !_ready || Mount.Run.Revoked ) { Conceal(); return; }
		if ( !_shown && !_refresh ) Move();
		if ( changed && _counted == Set.Frame ) Set.Scheduler.Updates++;
	}

	public void Place( double now, int design )
	{
		Drawing = _visible || _probe;
		if ( Mount is not null )
		{
			if ( _steady && !_move && !Script && _shown && Mount.Wanted && !Mount.Run.Closed && _counted == Set.Frame - 1 )
			{
				_counted = Set.Frame;
				Set.Scheduler.Placed++;
				return;
			}
			if ( Mount.Run.Closed ) { Conceal(); return; }
			if ( !_visible || !Mount.Wanted || Mount.Run.Revoked || Withdrawn ) Conceal();
			else if ( _ready && Mount.Open )
			{
				if ( _move || !_shown ) Move();
				else Count();
			}
			if ( !Script && _shown && Mount.Open == Mount.Wanted )
			{
				if ( _steady ) return;
				if ( Projection.PendingAt < 0 ) Projection.PendingAt = now;
				if ( !_retry && _design == design && !Mount.Run.Dirty && Waiting == 0 && !(_tracks && _move && Mount.Run.ProjectionChanged) )
				{
					if ( Set.Frame < Projection.NextValue && (now < Projection.ValueBy || !Projection.Combat) )
					{
						Set.Scheduler.Age( Projection );
						return;
					}
				}
			}
			if ( Mount.Idle( now ) )
			{
				Waiting = 0;
				Projection.PendingAt = -1;
				if ( !Script && _shown ) _revision = Set.App.State.Revision;
				return;
			}
		}
		if ( Drawing )
		{
			if ( Projection.PendingAt < 0 ) Projection.PendingAt = now;
			Set.Scheduler.Offer( this, Mount is null || !_ready || design != _design, Script );
		}
	}

	void Count()
	{
		if ( _counted == Set.Frame || _transform.EdgeOn || !Projection.Placed( Mount.Run ) || Mount.View.Suspended ) return;
		_counted = Set.Frame;
		Set.Scheduler.Placed++;
	}

	void Move()
	{
		if ( _shown && !_options.Fixed && _options.Scale <= 0f && _transform.Default
			&& MathF.Abs( Projection.X - _x ) < 0.5f && MathF.Abs( Projection.Y - _y ) < 0.5f
			&& MathF.Abs( Projection.Alpha - _alpha ) < 0.01f && (Projection.Alpha < 1f || _alpha >= 1f) )
		{
			Count();
			return;
		}
		var style = Mount.Parent.Style;
		if ( !_shown )
		{
			Mount.View.Resume();
			style.Display = DisplayMode.Flex;
			_shown = true;
		}
		if ( MathF.Abs( Projection.X - _x ) >= 0.5f ) { _x = Projection.X; style.Left = Length.Pixels( _x ); }
		if ( MathF.Abs( Projection.Y - _y ) >= 0.5f ) { _y = Projection.Y; style.Top = Length.Pixels( _y ); }
		if ( MathF.Abs( Projection.Alpha - _alpha ) >= 0.01f || Projection.Alpha >= 1f && _alpha < 1f )
		{
			_alpha = Projection.Alpha;
			style.Opacity = _alpha;
		}
		_transform.Apply( Mount, Projection.Scale, _options.Fixed, Actor.Left, Set.Roster.Facing );
		Count();
	}

	void Conceal()
	{
		if ( !_shown ) return;
		_shown = false;
		if ( _counted == Set.Scheduler.Frame ) { Set.Scheduler.Placed--; _counted = 0; }
		if ( Mount.Parent.IsValid() ) Mount.Parent.Style.Display = DisplayMode.None;
		if ( Mount.View.IsValid() ) Mount.View.Suspend();
	}

	public void Hide()
	{
		Waiting = 0;
		Projection.PendingAt = -1;
		Projection.NextValue = 0;
		Drawing = false;
		Conceal();
	}

	public void Reset()
	{
		Hide();
		_refresh = true;
		_visible = false;
		Projection.Forget();
	}

	public void Remove()
	{
		Hide();
		Mount.Remove();
		Set.App.Mounts.Remove( Mount );
		if ( Mount.Parent.IsValid() && !Mount.Parent.IsDeleting ) Mount.Parent.Delete( true );
		Mount = null;
		Withdrawn = false;
		_ready = false;
	}
}
