public sealed class SBTagMarker
{
	public string Module;
	public SBTagSpec Spec;
	public GameObject Target;
	public double Until;
	Connection _owner;
	Sandbox.UI.Panel _anchor;
	Vector3 _fixed;
	double _nextTrace;
	float _visibility;
	bool _clear;

	public static SBTagMarker Read( string module, JsonObject json, GameObject target )
	{
		var spec = SBTagSpec.Read( json );
		if ( spec is null || spec.Kind == "tag.prop" && !target.IsValid() ) return null;
		var marker = new SBTagMarker { Module = module, Spec = spec, Target = target, Until = RealTime.NowDouble + spec.Seconds };
		if ( spec.Kind == "tag.world" ) marker._fixed = SBMotion.Vector( SBGeometry.Single( spec.Point ) );
		return marker;
	}

	public void Remove()
	{
		if ( _anchor is not null && _anchor.IsValid() ) _anchor.Delete( true );
		_anchor = null;
	}

	bool Locate( SuperuserHost host )
	{
		if ( Spec.Kind == "tag.world" ) return true;
		if ( host is null || !host.IsValid() || host.Vanish.IsVanished( Spec.Subject ) ) return false;
		if ( _owner is null ) foreach ( var player in Connection.All )
		{
			if ( SuperuserHostState.PlayerId( player ) != Spec.Subject ) continue;
			_owner = player;
			break;
		}
		if ( _owner is null || !Connection.All.Contains( _owner ) || host.Vanish.IsOnlineVanished( _owner ) ) return false;
		if ( Spec.Kind == "tag.player" )
		{
			if ( host.Adapter is not null ) Target = host.Adapter.Body( _owner );
			else if ( !Target.IsValid() || Target.IsDestroyed || !Target.Active || Target.Scene != host.Scene || Target.Network.Owner != _owner
				|| Target.Components.Get<PlayerController>() is null ) Target = SBHudGeneric.Body( host.Scene, _owner );
		}
		if ( !Target.IsValid() || Target.IsDestroyed || !Target.Active || Target.Scene != host.Scene || (Target.Flags & GameObjectFlags.Hidden) != (GameObjectFlags)0 ) return false;
		if ( Spec.Kind == "tag.prop" && (host.Adapter is null || host.Adapter.ScriptOwner( Target ) != _owner) ) return false;
		if ( Spec.Kind == "tag.player" ) _fixed = Target.WorldPosition;
		else
		{
			var bounds = Target.GetBounds();
			_fixed = bounds.Center.WithZ( bounds.Maxs.z );
		}
		return true;
	}

	public void Draw( SBTagScreen screen, CameraComponent camera, SuperuserHost host, double now )
	{
		if ( !camera.IsValid() || screen.Hub.Gui.Suspended || !Locate( host ) ) { Hide(); Remove(); return; }
		var point = _fixed + Vector3.Up * (float)Spec.Height;
		var eye = camera.WorldPosition;
		var distance = point.Distance( eye );
		if ( SBGuiPreferences.Hidden() || !point.IsFinite || distance >= Spec.Distance || Vector3.Dot( point - eye, camera.WorldRotation.Forward ) <= 0f
			|| Spec.Kind == "tag.player" && _owner == Connection.Local && distance < 96f ) { Hide(); return; }
		var pos = camera.PointToScreenPixels( point );
		if ( pos.x < 0 || pos.y < 0 || pos.x >= Screen.Width || pos.y >= Screen.Height ) { Hide(); return; }
		if ( now >= _nextTrace && screen.TraceBudget > 0 )
		{
			screen.TraceBudget--;
			_nextTrace = now + 0.1;
			var hit = screen.Scene.Trace.Ray( eye, point ).WithoutTags( "trigger", "player" ).Run();
			_clear = !hit.StartedSolid && (!hit.Hit || hit.GameObject.IsValid() && Target.IsValid() && hit.GameObject.Root == Target.Root);
		}
		_visibility = Math.Clamp( _visibility + RealTime.Delta * (_clear ? 7f : -10f), 0f, 1f );
		if ( _visibility <= 0f ) { Hide(); return; }
		if ( _anchor is null )
		{
			_anchor = screen.Panel.AddChild( new Sandbox.UI.Panel() );
			_anchor.Style.Position = PositionMode.Absolute;
			_anchor.Style.PointerEvents = PointerEvents.None;
			_anchor.Style.Set( "transform", "translate(-50%,-100%)" );
		}
		_anchor.Style.Left = Length.Pixels( pos.x * screen.Panel.ScaleFromScreen );
		_anchor.Style.Top = Length.Pixels( pos.y * screen.Panel.ScaleFromScreen );
		_anchor.Style.Opacity = _visibility * Math.Clamp( (1f - distance / (float)Spec.Distance) * 4f, 0f, 1f );
		screen.Hub.Gui.Place( Module, Spec.Surface, Spec.Subject, _anchor );
	}

	void Hide()
	{
		_clear = false;
		_nextTrace = 0;
		_visibility = 0f;
		if ( _anchor is not null ) _anchor.Style.Opacity = 0f;
	}
}
