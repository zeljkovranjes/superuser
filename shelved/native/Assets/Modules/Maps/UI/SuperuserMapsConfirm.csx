/// <summary>Map details and the reload warning stay together. Opening a card never sends a change request.</summary>
public sealed class SuperuserMapsConfirm
{
	SuperuserMapsDetail _detail;
	Sandbox.UI.Label _warning;
	SuperuserSegmented _countdown;
	SuperuserButton _go;

	public SuperuserModal Modal { get; private set; }
	public SuperuserMapsSeen Server { get; private set; }
	public string Ident { get; private set; }
	public bool Restart { get; private set; }
	public bool Countdowns => _countdown is not null;

	public SuperuserMapsConfirm( Sandbox.UI.Panel parent, SuperuserMapsInfo map, SuperuserMapsSeen seen, bool countdowns, string seconds,
		System.Action<SuperuserMapsInfo> favourite, System.Action<string> confirmed )
	{
		Server = seen;
		Ident = map.Ident;
		Restart = seen is not null && seen.Map == Ident;
		Modal = SuperuserModal.Open( parent, "sm", SuperuserLocale.Text( Restart ? "Restart the map?" : "Change the map?" ), "" );
		Modal.AddClass( "maps-confirm" );
		Modal.StyleSheet.Load( SuperuserMapsSection.StyleSheetPath );
		Modal.CloseButton.Tooltip = "";
		System.Action toggle = () => { favourite( _detail.Map ); };
		_detail = Modal.Body.AddChild( new SuperuserMapsDetail( null, toggle ) );
		_warning = Modal.Body.AddChild( new Sandbox.UI.Label( "", "modal-text" ) );
		if ( countdowns )
		{
			_countdown = Modal.Body.AddChild( new SuperuserSegmented() );
			_countdown.Add( "0", SuperuserLocale.Text( "Now" ), "", "" );
			_countdown.Add( "10", "10s", "", "" );
			_countdown.Add( "30", "30s", "", "" );
			_countdown.Add( "60", "60s", "", "" );
			_countdown.Set( seconds, false );
		}
		System.Action cancel = () => { Modal.Close(); };
		Modal.AddAction( SuperuserLocale.Text( "Cancel" ), "secondary", cancel );
		System.Action yes = () => { confirmed( Countdowns ? _countdown.Value : "0" ); };
		_go = Modal.AddAction( SuperuserLocale.Text( Restart ? "Restart Map" : "Change Map" ), "destructive danger", yes );
	}

	public void Show( SuperuserMapsInfo map, bool mayFavourite )
	{
		_detail.Show( map, Server, mayFavourite );
		_detail.Reveal();
		var ready = Server is not null && Server.Heard;
		var busy = ready && Server.Stage != "";
		_warning.Text = !ready ? SuperuserLocale.Text( "Waiting for the server." )
			: busy ? SuperuserLocale.Text( "A map change is already under way." )
			: SuperuserLocale.Text( Restart ? "Everyone on the server reloads, and the map starts over." : "Everyone on the server reloads into this map." );
		_go.SetEnabled( ready && !busy, "" );
	}
}
