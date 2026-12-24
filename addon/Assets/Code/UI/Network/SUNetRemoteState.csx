/// <summary>What stands in place of another server's sections until its first answer, or when it won't answer: never an empty list.</summary>
public sealed class SUNetRemoteState : Sandbox.UI.Panel
{
	SuperuserMenuRoot _root;
	SuperuserStatusMark _mark;
	Sandbox.UI.Label _detail;
	float _next;

	public SUNetRemoteState( SuperuserMenuRoot root )
	{
		_root = root;
		AddClass( "menu-state net-remote-state" );
		_mark = AddChild( new SuperuserStatusMark( "" ) );
		_detail = AddChild( new Sandbox.UI.Label( "", "menu-state-text" ) );
		System.Action back = () => { _root.ShowServer( "" ); };
		SUNetWords.Button( this, "Return to Local Server", "secondary", back );
	}

	public override void Tick()
	{
		base.Tick();
		if ( RealTime.Now < _next ) return;
		_next = RealTime.Now + 0.5f;
		var remote = _root.Data.Remote;
		var server = remote.State;
		if ( server is null ) return;
		_mark.Loading( remote.Waiting );
		if ( remote.Waiting )
		{
			_mark.Text = SuperuserLocale.Text( "Asking" ) + " " + server.Name;
			var passed = (int)(RealTime.Now - remote.OpenedAt);
			var due = server.Live && server.PollMs > 0 ? Math.Max( 1, (int)(server.PollMs / 1000) - (int)((DateTime.UtcNow.Ticks - server.SeenTicks) / 10000000L) ) : 0;
			_detail.Text = due > 0 ? $"It checks in within {SUNetWords.Length( due )}. Waiting for {passed}s." : $"Waiting for its next check-in, for {passed}s now.";
			return;
		}
		_mark.Text = remote.Refused != "" ? remote.Refused : remote.Offline ? SuperuserLocale.Text( "This server is offline." ) : SuperuserLocale.Text( "You have no staff rank on this server." );
		_detail.Text = remote.Refused != "" ? "" : remote.Offline ? SuperuserLocale.Text( "Its panel opens once it checks in again." ) : SuperuserLocale.Text( "Your network rank doesn't exist there, or its owner hasn't accepted it yet." );
	}
}
