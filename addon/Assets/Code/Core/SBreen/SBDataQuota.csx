/// <summary>Logical file sizes, not the number of copies. Older or no-longer-declared tables still count.</summary>
public sealed class SBDataQuota
{
	public const int Maximum = 2097152;
	Dictionary<string, long> _sizes = new Dictionary<string, long>();
	long _total;
	public bool OverLimit => _total > Maximum;
	public long Available( string scope ) => Maximum - _total + (_sizes.ContainsKey( scope ) ? _sizes[scope] : 0L);

	public void Account( string scope, long size )
	{
		if ( _sizes.ContainsKey( scope ) ) _total -= _sizes[scope];
		_sizes[scope] = size;
		_total += size;
	}

	public bool Reserve( string scope, int size )
	{
		var old = _sizes.ContainsKey( scope ) ? _sizes[scope] : 0L;
		if ( size > old && _total - old + size > Maximum ) return false;
		Account( scope, size );
		return true;
	}
}
