/// <summary>What an addon still has to hear, because its events paused when it happened. In order, and bounded.</summary>
public sealed class SuperuserAddonQueue
{
	public const int Maximum = 512;

	List<string> _hooks = new List<string>();
	List<System.Action<SuperuserModule>> _calls = new List<System.Action<SuperuserModule>>();
	List<Connection> _about = new List<Connection>();
	public int Count => _calls.Count;

	/// <summary>False when it is full: then the newest is lost.</summary>
	public bool Add( string hook, Connection about, System.Action<SuperuserModule> call )
	{
		if ( _calls.Count >= Maximum ) return false;
		_hooks.Add( hook );
		_calls.Add( call );
		_about.Add( about );
		return true;
	}

	public string Hook => _hooks[0];

	public System.Action<SuperuserModule> Take()
	{
		var call = _calls[0];
		Remove( 0 );
		return call;
	}

	/// <summary>A player left before the addon heard that they joined: it hears neither. True when that was so.</summary>
	public bool Forget( Connection player )
	{
		var found = false;
		for ( int i = _calls.Count - 1; i >= 0; i-- )
		{
			if ( _about[i] != player ) continue;
			Remove( i );
			found = true;
		}
		return found;
	}

	void Remove( int index )
	{
		_hooks.RemoveAt( index );
		_calls.RemoveAt( index );
		_about.RemoveAt( index );
	}
}
