public sealed class SBTagScreen : PanelComponent
{
	public SBHub Hub;
	public int TraceBudget;
	SuperuserHost _host;
	List<SBTagMarker> _markers = new List<SBTagMarker>();
	int _first;
	bool _ready;

	public static SBTagScreen Create( SBHub hub )
	{
		var holder = hub.Scene.CreateObject( false );
		holder.Flags = holder.Flags | GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked | GameObjectFlags.Hidden;
		holder.Name = "Superuser world tags";
		holder.NetworkMode = NetworkMode.Never;
		holder.Components.Create<ScreenPanel>().ZIndex = SBChatLayout.Layer - 3;
		var screen = holder.Components.Create<SBTagScreen>();
		screen.Hub = hub;
		holder.Enabled = true;
		return screen;
	}

	protected override void OnTreeFirstBuilt()
	{
		base.OnTreeFirstBuilt();
		SuperuserTooltip.Suppress( Panel );
		Panel.Style.Position = PositionMode.Absolute;
		Panel.Style.Width = Length.Percent( 100 );
		Panel.Style.Height = Length.Percent( 100 );
		Panel.Style.PointerEvents = PointerEvents.None;
		_ready = true;
	}

	public void Put( SBTagMarker marker )
	{
		Remove( marker.Module, marker.Spec.Id );
		if ( _markers.Count < 96 ) _markers.Add( marker );
	}

	public void Remove( string module, string id )
	{
		for ( int i = _markers.Count - 1; i >= 0; i-- )
		{
			if ( _markers[i].Module != module || _markers[i].Spec.Id != id ) continue;
			_markers[i].Remove();
			_markers.RemoveAt( i );
		}
	}

	protected override void OnPreRender()
	{
		if ( !_ready ) return;
		var now = RealTime.NowDouble;
		for ( int i = _markers.Count - 1; i >= 0; i-- )
		{
			if ( _markers[i].Until > now ) continue;
			_markers[i].Remove();
			_markers.RemoveAt( i );
		}
		if ( !Hub.IsValid() || Hub.GameObject.IsDestroyed || _markers.Count == 0 ) { GameObject.Destroy(); return; }
		if ( !_host.IsValid() ) _host = SuperuserHost.Find( Scene );
		var camera = Scene.Camera;
		TraceBudget = 16;
		_first = (_first + 16) % _markers.Count;
		for ( int i = 0; i < _markers.Count; i++ ) _markers[(_first + i) % _markers.Count].Draw( this, camera, _host, now );
	}
}
