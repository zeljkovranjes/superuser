/// <summary>Keep the last known owner, not the physics simulator. Disabled or culled roots aren't destructions.</summary>
public sealed class SBMenuProps
{
	Dictionary<Guid, GameObject> _roots = new Dictionary<Guid, GameObject>();
	Dictionary<Guid, Connection> _owners = new Dictionary<Guid, Connection>();
	Dictionary<Guid, string> _names = new Dictionary<Guid, string>();
	List<Guid> _order = new List<Guid>();
	int _next;
	double _discover;

	public void Spawn( List<GameObject> items )
	{
		for ( int i = 0; i < items.Count && i < 512; i++ ) Track( items[i] );
	}

	void Track( GameObject root )
	{
		if ( _roots.Count >= 4096 || !root.IsValid() || _roots.ContainsKey( root.Id ) || SBMenuSandbox.Prop( root ) is null ) return;
		_roots[root.Id] = root;
		_order.Add( root.Id );
		_owners[root.Id] = root.Components.Get<Ownable>().Owner;
		_names[root.Id] = SBChatText.Clean( root.Name, 128 );
	}

	public void Step( SuperuserSandboxAdapter adapter, SBMenuEvents events )
	{
		// Rotate over a bounded slice; swap-delete keeps destruction O(1) even on cleanup.
		if ( _next >= _order.Count ) _next = 0;
		for ( int i = 0; i < 256 && _next < _order.Count; i++ )
		{
			var id = _order[_next];
			var root = _roots[id];
			if ( root.IsValid() && !root.IsDestroyed )
			{
				if ( root.Active ) _owners[id] = adapter.ScriptOwner( root );
				_next++;
				continue;
			}
			var owner = _owners[id];
			var name = _names[id];
			_order[_next] = _order[_order.Count - 1];
			_order.RemoveAt( _order.Count - 1 );
			_roots.Remove( id );
			_owners.Remove( id );
			_names.Remove( id );
			if ( owner is not null ) events.Removed( owner, name );
		}
		if ( RealTime.NowDouble < _discover ) return;
		_discover = RealTime.NowDouble + 2.0;
		var seen = 0;
		foreach ( var prop in adapter.Scene.GetAllComponents<Prop>() )
		{
			if ( ++seen > 4096 || _roots.Count >= 4096 ) break;
			Track( prop.GameObject );
		}
	}
}
