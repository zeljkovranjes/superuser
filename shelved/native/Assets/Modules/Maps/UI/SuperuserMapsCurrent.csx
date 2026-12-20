/// <summary>
/// The session strip shared by both Server tabs. A countdown or refusal stays with the current map;
/// session actions attach beside Restart when the section builds.
/// </summary>
public sealed class SuperuserMapsCurrent : Sandbox.UI.Panel
{
	Sandbox.UI.Panel _thumb;
	Sandbox.UI.Label _glyph;
	Sandbox.UI.Label _title;
	SuperuserButton _ident;
	Sandbox.UI.Label _status;
	SuperuserButton _cancel;
	SuperuserButton _restart;
	string _thumbShown = "";
	int _left = -1;
	bool _canCancel;

	public bool Ready { get; private set; }
	public bool Countdown { get; private set; }
	public System.Action Dismiss { get; set; }

	public SuperuserMapsCurrent( System.Action restart, System.Action cancel )
	{
		AddClass( "maps-current" );
		_thumb = AddChild<Sandbox.UI.Panel>( "maps-current-thumb" );
		_glyph = SuperuserIcons.Add( _thumb, "flag" );
		var words = AddChild<Sandbox.UI.Panel>( "maps-current-words" );
		_title = SuperuserText.Clip( words.AddChild( new Sandbox.UI.Label( "" ) ) );
		_title.AddClass( "maps-current-title" );
		System.Action copy = () =>
		{
			if ( _ident.Text != "" ) SuperuserPlayerMenu.Copy( this, SuperuserLocale.Text( "Map ID" ), _ident.Text );
		};
		_ident = words.AddChild( new SuperuserButton( "", "ghost maps-current-ident hidden", copy ) );
		SuperuserIcons.Add( _ident, "copy" );
		_status = SuperuserText.Clip( words.AddChild( new Sandbox.UI.Label( "" ) ) );
		_status.AddClass( "maps-current-status hidden" );
		System.Action stop = () =>
		{
			if ( _canCancel && SuperuserMenuSections.Data( this ).Has( SuperuserMapsModule.CountdownPermission ) ) cancel();
		};
		_cancel = AddChild( new SuperuserButton( SuperuserLocale.Text( "Cancel" ), "secondary hidden", stop ) );
		System.Action reload = () =>
		{
			if ( Ready && SuperuserMapsSession.Command( SuperuserMenuSections.Data( this ), "restart" ) is not null ) restart();
		};
		_restart = Quick( "Restart Map", "restore", reload );
	}

	public SuperuserButton Quick( string title, string icon, System.Action click )
	{
		var button = AddChild( new SuperuserButton( SuperuserLocale.Text( title ), "secondary maps-quick hidden", click ) );
		button.SetChildIndex( SuperuserIcons.Add( button, icon ), 0 );
		return button;
	}

	/// <summary>Shows the map being played (null: not known yet).</summary>
	public void Show( SuperuserMapsInfo map )
	{
		_title.Text = map is null ? SuperuserLocale.Text( "Loading..." ) : map.Title;
		_ident.Text = map is null ? "" : map.Ident;
		_ident.SetClass( "hidden", _ident.Text == "" );
		var thumb = map is null ? "" : map.Thumb;
		_glyph.SetClass( "hidden", map is null || thumb != "" );
		if ( thumb == _thumbShown ) return;
		_thumbShown = thumb;
		if ( thumb == "" ) _thumb.Style.BackgroundImage = null;
		else _thumb.Style.SetBackgroundImage( thumb );
	}

	/// <summary>The change under way, or the last refusal (<paramref name="refusal"/>, "" for none). Call on news and once a second.</summary>
	public void Status( SuperuserMapsSeen seen, string refusal, bool force )
	{
		var stage = seen is null ? "" : seen.Stage;
		var left = stage == "counting" ? Math.Max( 0, (int)Math.Ceiling( seen.ChangeAt - RealTime.Now ) ) : -1;
		if ( !force && left == _left ) return;
		_left = left;
		var title = seen is null ? "" : seen.ChangeTitle;
		var restart = seen is not null && seen.ChangeRestart;
		_status.Text = stage == "checking" ? $"Checking {title} on sbox.game"
			: stage == "counting" ? (restart ? $"Restarting in {left} s" : $"Changing to {title} in {left} s")
			: stage == "loading" ? (restart ? "Restarting now" : $"Loading {title}")
			: refusal != "" ? refusal : "";
		_status.SetClass( "red", stage == "" && refusal != "" );
		_status.SetClass( "hidden", _status.Text == "" );
		var data = SuperuserMenuSections.Data( this );
		Countdown = seen is not null && seen.Countdown && data.Has( SuperuserMapsModule.CountdownPermission );
		_canCancel = Countdown && (stage == "checking" || stage == "counting");
		_cancel.SetClass( "hidden", !_canCancel );
		Ready = stage == "" && seen is not null && SuperuserPlayerCommandsMapTarget.CanRestart( seen.Map );
		_restart.SetEnabled( Ready, "" );
		_restart.SetClass( "hidden", _canCancel || SuperuserMapsSession.Command( data, "restart" ) is null );
	}

	/// <summary>Lets go of the thumbnail (the page closed).</summary>
	public void Forget()
	{
		_thumbShown = "";
		_thumb.Style.BackgroundImage = null;
		_left = -1;
		Ready = false;
		_canCancel = false;
		var dismiss = Dismiss;
		if ( dismiss is not null ) dismiss();
	}
}
