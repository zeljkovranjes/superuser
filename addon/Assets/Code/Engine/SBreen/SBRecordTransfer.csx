/// <summary>Chunks are ordered, scoped to a single request and cannot extend their own deadline.</summary>
public sealed class SBRecordTransfer
{
	public Guid Ticket;
	public string Module;
	public bool Snapshot;
	public bool Stats;
	public bool Layouts;
	public System.Action<JsonObject> Done;
	public double Deadline = RealTime.NowDouble + 12.0;
	int _next;
	int _count;
	StringBuilder _text;

	public string Append( int index, int count, string piece )
	{
		if ( index != _next || index < 0 || index >= count || count > SBHub.MaxParts || string.IsNullOrEmpty( piece )
			|| piece.Length > SBHub.Chunk || RealTime.NowDouble > Deadline ) return null;
		if ( index == 0 )
		{
			if ( count == 1 ) return piece;
			_count = count;
			_text = new StringBuilder();
		}
		if ( count != _count ) return null;
		_text.Append( piece );
		_next++;
		return _next == count ? _text.ToString() : null;
	}
}
