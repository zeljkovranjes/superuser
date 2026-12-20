/// <summary>
/// The host's active watches, indexed by connection, not account. A reconnect must neither inherit control
/// restrictions nor become the target of an old camera. The host walks viewers backwards to revoke watches.
/// </summary>
public sealed class SuperuserPlayerCommandsWatches
{
	List<Guid> _viewers = new List<Guid>();
	Dictionary<Guid, Guid> _targets = new Dictionary<Guid, Guid>();

	public int Count => _viewers.Count;
	public Guid Viewer( int index ) => _viewers[index];
	public bool Active( Guid viewer ) => _targets.ContainsKey( viewer );
	public Guid Target( Guid viewer ) => Active( viewer ) ? _targets[viewer] : Guid.Empty;

	// Each online connection has at most one view. Switching replaces it without a stop/start gap.
	public bool Start( Guid viewer, Guid target )
	{
		if ( viewer == Guid.Empty || target == Guid.Empty || viewer == target ) return false;
		if ( !Active( viewer ) ) _viewers.Add( viewer );
		else if ( _targets[viewer] == target ) return false;
		_targets[viewer] = target;
		return true;
	}

	public bool Stop( Guid viewer )
	{
		if ( !_targets.Remove( viewer ) ) return false;
		_viewers.Remove( viewer );
		return true;
	}
}
