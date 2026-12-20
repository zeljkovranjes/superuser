/// <summary>One recipient, one bounded transfer. No evidence is replicated, cached by the module, or returned to a script.</summary>
public sealed class SBEvidenceTransfer
{
	public const int Maximum = 458752;
	Guid _ticket;
	int _next;
	int _count;
	double _until;
	StringBuilder _buffer;

	public static bool Send( SuperuserHost host, Connection caller, string permission, JsonObject item )
	{
		item["permission"] = JsonValue.Create( permission );
		if ( Connection.Local is not null && caller.Id == Connection.Local.Id ) return Show( host.Scene, item );
		var text = item.ToJsonString();
		if ( text.Length > Maximum ) return false;
		var hub = SBHub.Ensure( host );
		var parts = SBHub.Pieces( text );
		var ticket = Guid.NewGuid();
		using ( Rpc.FilterInclude( caller ) )
			for ( int i = 0; i < parts.Count; i++ ) hub.EvidencePart( ticket, i, parts.Count, parts[i] );
		return true;
	}

	public void Receive( Scene scene, Guid ticket, int index, int count, string piece )
	{
		if ( piece is null || piece.Length > SBHub.Chunk || count < 1 || count > Maximum / (SBHub.Chunk - 1) + 1 || index < 0 || index >= count ) return;
		if ( index == 0 )
		{
			_ticket = ticket;
			_next = 0;
			_count = count;
			_until = RealTime.NowDouble + 10;
			_buffer = new StringBuilder();
		}
		if ( _buffer is null || _ticket != ticket || _next != index || _count != count ) return;
		if ( RealTime.NowDouble > _until || _buffer.Length + piece.Length > Maximum ) { _buffer = null; return; }
		_buffer.Append( piece );
		if ( ++_next != count ) return;
		var text = _buffer.ToString();
		_buffer = null;
		Show( scene, SuperuserJson.Parse( text ) );
	}

	static bool Show( Scene scene, JsonObject item )
	{
		var permission = SuperuserJson.Text( item, "permission", SuperuserKey.MaximumLength, "Module viewer" );
		foreach ( var menu in scene.GetAllComponents<SuperuserMenu>() )
		{
			if ( !menu.IsValid() || !menu.Data.Has( permission ) || !menu.Data.Has( SuperuserPermissions.AuditRead ) || !menu.OpenNow() ) continue;
			if ( item["shot"] is null ) return SuperuserLogReplay.Play( menu.Root, permission, item );
			if ( !menu.Data.Has( SuperuserPermissions.Screenshot ) ) return false;
			var target = SuperuserJson.Text( item, "target", 20, "Screenshot" );
			var shot = SuperuserJson.Text( item, "shot", SuperuserScreenshotRecord.MaximumIdLength, "Screenshot" );
			if ( !SuperuserSteamId.IsValid( target ) || !SuperuserScreenshotRecord.IsId( shot ) ) return false;
			SuperuserScreenshotViewer.Open( menu.Root, target, shot );
			return true;
		}
		return false;
	}
}
