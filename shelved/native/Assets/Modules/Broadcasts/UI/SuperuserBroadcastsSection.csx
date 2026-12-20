/// <summary>One message per line. The synced rotation is also the last confirmed draft.</summary>
public sealed class SuperuserBroadcastsSection : SuperuserMenuSection
{
	SuperuserTextField _lines;
	Sandbox.UI.Label _timing;
	Sandbox.UI.Label _status;
	Sandbox.UI.Label _count;
	SuperuserButton _save;
	SuperuserButton _revert;
	SuperuserButton _settings;
	SuperuserBroadcastsNet _net;
	int _settingsVersion = -1;
	string _seen = "";
	string _draft;
	string _pending;
	float _sentAt;

	public override string Id() => "broadcasts";
	public override string Title() => SuperuserLocale.Text( "Broadcasts" );
	public override string Icon() => "wireless";
	public override int Order() => 74;
	public override string Permission() => SuperuserBroadcastsModule.Manage;
	public override string Module() => "broadcasts";

	public override void Build( Sandbox.UI.Panel body )
	{
		body.StyleSheet.Load( "Modules/Broadcasts/UI/SuperuserBroadcasts.scss" );
		var editor = body.AddChild<Sandbox.UI.Panel>( "broadcast-editor superuser-scroll" );
		var header = editor.AddChild<Sandbox.UI.Panel>( "broadcast-bar" );
		Label( header, "Rotating messages", "broadcast-title" );
		_count = Label( header, "", "broadcast-count" );
		Label( editor, "Write one message per line. Clear the list to stop the rotation.", "menu-note" );
		_lines = editor.AddChild( new SuperuserTextField() );
		_lines.AddClass( "superuser-field" );
		_lines.AddClass( "menu-multiline" );
		_lines.Multiline = true;
		_lines.MaxLength = 8000;
		_lines.Placeholder = SuperuserLocale.Text( "Welcome to {hostname}, {player}.\nYou are playing on {map}." );
		var tokens = editor.AddChild<Sandbox.UI.Panel>( "broadcast-bar broadcast-tokens" );
		Label( tokens, "Placeholders", "broadcast-hint" );
		foreach ( var token in new[] { "{player}", "{name}", "{map}", "{hostname}" } )
			tokens.AddChild( new Sandbox.UI.Label( token ) ).AddClass( "superuser-kbd" );
		var schedule = editor.AddChild<Sandbox.UI.Panel>( "broadcast-bar broadcast-schedule" );
		_timing = Label( schedule, "", "broadcast-timing" );
		System.Action settings = () => { SuperuserMenuSections.Go( body, "settings", "broadcasts.interval" ); };
		_settings = schedule.AddChild( new SuperuserButton( SuperuserLocale.Text( "Settings" ), "ghost", settings ) );
		var footer = body.AddChild<Sandbox.UI.Panel>( "broadcast-bar" );
		_status = Label( footer, "", "broadcast-status" );
		System.Action revert = () => { _lines.Text = _seen; _draft = null; };
		_revert = footer.AddChild( new SuperuserButton( SuperuserLocale.Text( "Revert" ), "ghost", revert ) );
		System.Action save = Save;
		_save = footer.AddChild( new SuperuserButton( SuperuserLocale.Text( "Save messages" ), "primary", save ) );
	}

	static Sandbox.UI.Label Label( Sandbox.UI.Panel parent, string text, string style )
	{
		var label = parent.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( text ) ) );
		label.AddClass( style );
		return label;
	}

	public override void Update()
	{
		var data = SuperuserMenuSections.Data( _lines );
		if ( data.SettingsVersion != _settingsVersion )
		{
			_settingsVersion = data.SettingsVersion;
			var interval = "";
			var center = "";
			foreach ( var setting in data.Settings() )
			{
				if ( setting.Key == "broadcasts.interval" ) interval = setting.Value;
				if ( setting.Key == "broadcasts.center" ) center = setting.Value;
			}
			_settings.SetClass( "hidden", string.IsNullOrEmpty( interval ) );
			_timing.Text = string.IsNullOrEmpty( interval ) ? SuperuserLocale.Text( "Messages rotate in chat." )
				: SuperuserLocale.Format( "Every {0} seconds in chat", interval, null, null )
				+ (string.IsNullOrEmpty( center ) || center == "0" ? "" : SuperuserLocale.Format( ", also on screen for {0} seconds", center, null, null ));
		}

		if ( _net is null || !_net.IsValid() ) _net = SuperuserBroadcastsNet.Find( Game.ActiveScene );
		if ( _net is null ) return;
		var body = _net.Body ?? "";
		var draft = _lines.Text ?? "";
		if ( body != _seen )
		{
			if ( draft == _seen )
			{
				_lines.Text = body;
				draft = body;
			}
			_seen = body;
			_draft = null;
		}
		if ( _pending is not null )
		{
			if ( body != _pending && RealTime.Now - _sentAt < 10f ) return;
			var saved = body == _pending;
			_pending = null;
			Refresh( draft );
			if ( !saved ) Status( "Save not confirmed. Your draft is still here.", true );
			else if ( draft == body ) Status( "Saved.", false );
		}
		else if ( _draft != draft ) Refresh( draft );
	}

	void Status( string message, bool error )
	{
		_status.Text = SuperuserLocale.Text( message );
		_status.SetClass( "error", error );
	}

	void Refresh( string draft )
	{
		_draft = draft;
		var count = 0;
		var problem = "";
		foreach ( var line in draft.Split( '\n' ) )
		{
			if ( string.IsNullOrWhiteSpace( line ) ) continue;
			count++;
			if ( line.Trim().Length > 240 ) problem = "Each message can have up to 240 characters.";
		}
		if ( count > 32 ) problem = "Use at most 32 messages.";
		_count.Text = count + " / 32";
		var dirty = draft != _seen;
		_revert.SetEnabled( dirty, "" );
		_save.SetEnabled( dirty && problem == "", SuperuserLocale.Text( problem ) );
		Status( problem != "" ? problem : dirty ? "Unsaved changes" : "", problem != "" );
	}

	void Save()
	{
		if ( _net is null || !_net.IsValid() )
		{
			Status( "Broadcasts isn't running.", true );
			return;
		}
		var lines = new List<string>();
		var items = new JsonArray();
		foreach ( var line in (_lines.Text ?? "").Split( '\n' ) )
		{
			var text = line.Trim();
			if ( text == "" ) continue;
			if ( text.Length > 240 || lines.Count >= 32 ) return;
			lines.Add( text );
			items.Add( JsonValue.Create( text ) );
		}
		var root = new JsonObject();
		root["lines"] = items;
		var json = root.ToJsonString();
		if ( json.Length > 8000 )
		{
			Status( "The encoded list is too long. Shorten the messages.", true );
			return;
		}
		var normalized = string.Join( "\n", lines );
		_lines.Text = normalized;
		Refresh( normalized );
		if ( normalized == _seen ) return;
		_pending = normalized;
		_sentAt = RealTime.Now;
		_save.SetEnabled( false, "" );
		_revert.SetEnabled( false, "" );
		Status( "Saving...", false );
		_net.AskSave( json );
	}
}
