public sealed class SBGuiRoute
{
	public int Slot;
	public string Match, Design;
	public long Priority;
	public bool List;

	public int Position( string value )
	{
		if ( !List ) return value == Match ? 0 : -1;
		var start = 0;
		while ( start < value.Length )
		{
			var at = value.IndexOf( Match, start, StringComparison.Ordinal );
			if ( at < 0 ) return -1;
			var end = at + Match.Length;
			if ( (at == 0 || value[at - 1] == ',') && (end == value.Length || value[end] == ',') ) return at;
			start = at + 1;
		}
		return -1;
	}
}
