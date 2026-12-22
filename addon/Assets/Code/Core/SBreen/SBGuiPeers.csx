/// <summary>Connection ids, not player count or Steam id: detects reconnects between adjacent ticks.</summary>
public sealed class SBGuiPeers
{
	List<Guid> _ids = new List<Guid>();
	int _index;
	bool _changed;
	public int Revision;

	public void Visit( Guid id )
	{
		if ( _index >= SuperuserArgumentParser.MaximumOnlinePlayers ) return;
		if ( _index == _ids.Count ) { _ids.Add( id ); _changed = true; }
		else if ( _ids[_index] != id ) { _ids[_index] = id; _changed = true; }
		_index++;
	}

	public void Finish()
	{
		if ( _index < _ids.Count ) { _ids.RemoveRange( _index, _ids.Count - _index ); _changed = true; }
		if ( _changed ) Revision++;
		_index = 0;
		_changed = false;
	}
}
