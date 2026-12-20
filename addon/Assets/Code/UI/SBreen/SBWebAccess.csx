/// <summary>Only the user picks a URL. The host approves its domain, never supplies a browser destination.</summary>
public sealed class SBWebAccess
{
	Guid _ticket;
	Sandbox.UI.Panel _source;
	string _address;
	double _until;

	public static void Prompt( Sandbox.UI.Panel source, string address )
	{
		var domain = SBWebPolicy.Host( address );
		if ( domain == "" ) return;
		var modal = SuperuserModal.Open( source, "sm", "Open external link?", "" );
		SBRegistryRow.Plain( modal.Body, "modal-text", domain );
		System.Action cancel = modal.Close;
		System.Action open = () =>
		{
			modal.Close();
			var hub = SBHub.Find();
			if ( hub is not null ) hub.Web.Request( hub, source, address );
		};
		modal.AddAction( "Cancel", "ghost", cancel );
		modal.AddAction( "Open link", "secondary", open );
	}

	public void Request( SBHub hub, Sandbox.UI.Panel source, string address )
	{
		var domain = SBWebPolicy.Host( address );
		if ( domain == "" || !source.IsValid() || !source.IsVisible ) return;
		_source = source;
		_address = address;
		_ticket = Guid.NewGuid();
		_until = RealTime.NowDouble + 5;
		if ( SuperuserHost.IsHostMachine() ) Check( hub, Connection.Local, _ticket, domain );
		else hub.CheckSite( _ticket, domain );
	}

	public void Check( SBHub hub, Connection caller, Guid ticket, string domain )
	{
		if ( !SuperuserHost.IsHostMachine() || caller is null || hub.GameObject.Network.Owner is not null || ticket == Guid.Empty
			|| string.IsNullOrEmpty( domain ) || domain.Length > 253 ) return;
		var host = SuperuserHost.Find( hub.Scene );
		var state = host?.State;
		if ( state is null || !state.IsReady || !state.SpendRequest( caller ) ) return;
		var allowed = !state.IsMigrated && SBTrustedList.TrustedHost( domain, SBTrustedDomains.Read( state ) );
		if ( !allowed ) host.SendNotice( caller, "This site is not on the server's trusted domains list." );
		if ( caller == Connection.Local ) Receive( ticket, allowed );
		else using ( Rpc.FilterInclude( caller ) ) hub.SiteResult( ticket, allowed );
	}

	public void Receive( Guid ticket, bool allowed )
	{
		if ( ticket == Guid.Empty || ticket != _ticket ) return;
		var address = _address;
		var source = _source;
		_ticket = Guid.Empty;
		_address = null;
		_source = null;
		if ( allowed && RealTime.NowDouble < _until && source is not null && source.IsValid() && source.IsVisible
			&& !Game.IsPaused && !Game.IsOnMenu && !Game.IsMainMenuVisible ) Game.Overlay.OpenUrl( address );
	}
}
