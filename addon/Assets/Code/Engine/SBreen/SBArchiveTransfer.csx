/// <summary>The hub owns one client inbox. Each outgoing transfer owns its recipient, never a replicated property or a shared viewer buffer.</summary>
public sealed class SBArchiveTransfer
{
	SBArchiveInbox _inbox;
	public Connection Viewer;
	public string Permission;
	public string Gate;
	public SBArchiveEntry Entry;
	public string Payload;
	Guid _ticket;
	int _next;
	double _expires;

	// Called only after rechecking the viewer, selected range and command gate for this batch.
	public bool Finished( SuperuserHost host )
	{
		if ( _next == 0 )
		{
			_ticket = Guid.NewGuid();
			_expires = RealTime.NowDouble + 30;
		}
		if ( RealTime.NowDouble >= _expires ) return true;
		var hub = SBHub.Ensure( host );
		int count = (Payload.Length + SBHub.Chunk - 1) / SBHub.Chunk;
		var end = Math.Min( count, _next + 8 );
		using ( Rpc.FilterInclude( Viewer ) )
		{
			while ( _next < end )
			{
				var at = _next * SBHub.Chunk;
				hub.ArchivePart( _ticket, _next, count, Payload.Substring( at, Math.Min( SBHub.Chunk, Payload.Length - at ) ) );
				_next++;
			}
		}
		return _next == count;
	}

	public void Tick() => _inbox?.Expire( RealTime.NowDouble );

	public void Receive( Scene scene, Guid ticket, int index, int count, string piece )
	{
		if ( SuperuserHost.IsHostMachine() || scene != Game.ActiveScene || Rpc.Caller is not null && !Rpc.Caller.IsHost ) return;
		_inbox ??= new SBArchiveInbox();
		var text = _inbox.Accept( RealTime.NowDouble, SBHub.Chunk, ticket, index, count, piece );
		if ( text is not null ) Show( scene, text );
	}

	public static bool Show( Scene scene, string text )
	{
		SBArchiveWire wire;
		try { wire = SBArchiveWire.Decode( text ); }
		catch ( Exception error ) { Log.Warning( "[sBreen] Invalid private preview: " + error.Message ); return false; }
		return SBPreview.Open( scene, wire.Program, wire.Permission, wire.Snapshot );
	}
}
