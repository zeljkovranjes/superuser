/// <summary>Host store of area volumes and a simple enter notice.</summary>
public sealed class SuperuserAreasNet : Component
{
	List<SuperuserAreaVolume> _volumes = new List<SuperuserAreaVolume>();
	Dictionary<Guid, string> _inside = new Dictionary<Guid, string>();
	bool _readFailed;

	protected override void OnStart() => Load();

	protected override void OnUpdate()
	{
		if ( _volumes.Count == 0 || !SuperuserHost.IsHostMachine() || !Superuser.IsReady() ) return;
		var host = SuperuserHost.Find( Scene );
		if ( host is null ) return;
		var adapter = host.Adapter;
		if ( adapter is null ) return;
		foreach ( var connection in Connection.All )
		{
			var player = adapter.Body( connection );
			if ( player is null || !player.IsValid() || !player.Enabled ) continue;
			var id = connection.Id;
			var at = player.WorldPosition;
			// The last matching area wins when boxes overlap.
			var name = "";
			var message = "";
			for ( int i = _volumes.Count - 1; i >= 0; i-- )
			{
				var volume = _volumes[i];
				if ( !volume.Contains( at.x, at.y, at.z ) ) continue;
				name = volume.Name;
				message = volume.Message;
				break;
			}
			var previous = _inside.ContainsKey( id ) ? _inside[id] : "";
			if ( name == previous ) continue;
			if ( name == "" ) _inside.Remove( id );
			else _inside[id] = name;
			if ( message != "" ) Superuser.Notify( connection, message );
		}
	}

	public void Leave( Connection player ) => _inside.Remove( player.Id );

	public void Add( string name, string detail )
	{
		SuperuserAreaVolume volume;
		try { volume = SuperuserAreaVolume.Parse( name, detail ); }
		catch ( Exception e )
		{
			Superuser.Refuse( "invalid", e.Message );
			return;
		}
		if ( Save( volume.Name, volume ) ) Superuser.Reply( $"Added area {volume.Name}." );
	}

	public void Remove( string name )
	{
		if ( Save( name.Trim(), null ) ) Superuser.Reply( $"Removed area {name}." );
	}

	// Commit before changing active volumes. Replacing an area moves it to the end (highest priority).
	bool Save( string name, SuperuserAreaVolume replacement )
	{
		if ( _readFailed )
		{
			Superuser.Refuse( "conflict", "Repair the saved areas and reload the module before editing." );
			return false;
		}
		var items = new JsonArray();
		var index = -1;
		for ( var i = 0; i < _volumes.Count; i++ )
		{
			if ( _volumes[i].Name == name ) index = i;
			else items.Add( _volumes[i].Write() );
		}
		if ( replacement is not null ) items.Add( replacement.Write() );
		else if ( index < 0 )
		{
			Superuser.Refuse( "notfound", "There is no area with that name." );
			return false;
		}
		var root = new JsonObject();
		root["volumes"] = items;
		var problem = Superuser.ModuleWrite( SuperuserAreasModule.File, root.ToJsonString() );
		if ( problem is not null )
		{
			Superuser.Refuse( "conflict", problem );
			return false;
		}
		if ( index >= 0 ) _volumes.RemoveAt( index );
		if ( replacement is not null ) _volumes.Add( replacement );
		if ( _volumes.Count == 0 ) _inside.Clear();
		return true;
	}

	void Load()
	{
		try
		{
			var text = Superuser.ModuleRead( SuperuserAreasModule.File );
			if ( text is null ) return;
			var volumes = SuperuserJson.Array( SuperuserJson.Parse( text ), "volumes", 4096, "areas" );
			for ( var i = 0; i < volumes.Count; i++ )
				_volumes.Add( SuperuserAreaVolume.Read( SuperuserJson.Item( volumes, i, "area" ) ) );
		}
		catch ( Exception e )
		{
			_readFailed = true;
			_volumes.Clear();
			Log.Warning( "Areas: couldn't read volumes: " + e.Message );
		}
	}

	public void Halt() => _volumes.Clear();

	public static SuperuserAreasNet Find( Scene scene )
	{
		if ( scene is null ) return null;
		foreach ( var net in scene.GetAllComponents<SuperuserAreasNet>() )
			if ( !net.GameObject.IsDestroyed ) return net;
		return null;
	}

	public static void Ensure( Scene scene )
	{
		if ( Find( scene ) is not null ) return;
		var holder = scene.CreateObject( true );
		holder.Name = "Superuser areas";
		holder.Flags = holder.Flags | GameObjectFlags.NotSaved;
		holder.NetworkMode = NetworkMode.Never;
		Superuser.Own( holder );
		holder.Components.Create<SuperuserAreasNet>();
	}
}
