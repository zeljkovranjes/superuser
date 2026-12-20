/// <summary>Per-host, session-only references to the last 48 public player messages. Never index filtered lines.</summary>
public sealed class SBChatQuotes
{
	public const int Capacity = 48;
	public const string Marker = ">~";
	public const int HeaderLength = 35; // marker, 32 hex digits, space
	readonly string[] _keys = new string[Capacity];
	readonly string[] _lines = new string[Capacity];
	readonly HashSet<Guid>[] _audiences = new HashSet<Guid>[Capacity];
	int _next;

	public string Record( string name, SBValue segments )
	{
		var index = _next;
		_next = (_next + 1) % Capacity;
		_keys[index] = Guid.NewGuid().ToString( "N" );
		_lines[index] = SBChatText.QuoteExcerpt( name, SBChatText.Body( segments ) );
		_audiences[index] ??= new HashSet<Guid>();
		_audiences[index].Clear();
		return _keys[index];
	}

	public void Include( Guid recipient ) => _audiences[(_next + Capacity - 1) % Capacity].Add( recipient );

	public string Resolve( Guid sender, string wire )
	{
		if ( wire.Length <= HeaderLength || !wire.StartsWith( Marker ) || wire[HeaderLength - 1] != ' ' ) return "";
		var key = wire.Substring( Marker.Length, 32 );
		for ( int i = 0; i < Capacity; i++ )
			if ( _keys[i] == key && _audiences[i].Contains( sender ) ) return _lines[i];
		return "";
	}
}
