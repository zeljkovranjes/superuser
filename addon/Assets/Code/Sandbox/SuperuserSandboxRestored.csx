/// <summary>
/// Sandbox's map cleanup puts the map's destroyed objects back on the host alone. To players the networked ones aren't
/// there: they walk into nothing and can't grab or remove it. So each one is networked again here, as the map did when
/// it loaded.
/// </summary>
public sealed class SuperuserSandboxRestored
{
	HashSet<Guid> _present = new HashSet<Guid>();

	/// <summary>The host is about to clean the map: everything that exists now isn't something it puts back.</summary>
	public void Before( Scene scene )
	{
		_present.Clear();
		if ( !Networking.IsActive ) return;
		foreach ( var go in scene.GetAllObjects( false ) ) _present.Add( go.Id );
	}

	/// <summary>The cleanup is done. A parent comes before its children and takes them along.</summary>
	public void After( Scene scene )
	{
		if ( _present.Count == 0 ) return;
		foreach ( var go in scene.GetAllObjects( false ).ToList() )
			if ( !_present.Contains( go.Id ) && go.NetworkMode == NetworkMode.Object && !go.IsNetworkRoot ) go.NetworkSpawn( go.Enabled, null );
		_present.Clear();
	}
}
