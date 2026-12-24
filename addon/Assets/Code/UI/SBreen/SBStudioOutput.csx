/// <summary>A bounded, collapsible problems list and an explicit host console snapshot. No polling.</summary>
public sealed class SBStudioOutput : Sandbox.UI.Panel
{
	SuperuserSegmented _tabs;
	SuperuserIconButton _toggle;
	SuperuserIconButton _refresh;
	Sandbox.UI.Label _count;
	Sandbox.UI.Panel _issues;
	Sandbox.UI.Panel _console;
	Sandbox.UI.Panel _last;
	bool _open = true;
	System.Action<SBDiagnostic> _jump;
	System.Action _read;

	public SBStudioOutput( System.Action<SBDiagnostic> jump, System.Action read )
	{
		_jump = jump;
		_read = read;
		AddClass( "studio-drawer" );
		var bar = AddChild<Sandbox.UI.Panel>( "ui-nav" );
		_tabs = bar.AddChild<Sandbox.UI.Panel>( "ui-tabs" ).AddChild( new SuperuserSegmented() );
		_tabs.AddClass( "tabs" );
		_count = _tabs.Add( "issues", SuperuserLocale.Text( "Diagnostics" ), "", "" ).AddChild( new Sandbox.UI.Label( "", "studio-count" ) );
		_tabs.Add( "console", SuperuserLocale.Text( "Console" ), "", "" );
		_tabs.Set( "issues", false );
		System.Action<string> switchTab = value => { Expand( true ); };
		_tabs.Changed = switchTab;
		_refresh = bar.AddChild( new SuperuserIconButton( "reset", SuperuserLocale.Text( "Refresh console" ), "", read ) );
		System.Action toggle = () => Expand( !_open );
		_toggle = bar.AddChild( new SuperuserIconButton( "chevron-down", SuperuserLocale.Text( "Toggle output" ), "", toggle ) );
		_issues = AddChild<Sandbox.UI.Panel>( "studio-output superuser-scroll" );
		_console = AddChild<Sandbox.UI.Panel>( "studio-output superuser-scroll" );
		Expand( true );
	}

	public bool ShowingConsole => _open && _tabs.Value == "console";

	void Expand( bool open )
	{
		_open = open;
		SetClass( "collapsed", !open );
		_toggle.SetIcon( open ? "chevron-down" : "chevron-up" );
		_issues.SetClass( "hidden", !open || ShowingConsole );
		_console.SetClass( "hidden", !ShowingConsole );
		_refresh.SetClass( "hidden", !ShowingConsole );
		if ( ShowingConsole ) _read();
	}

	public void Reveal()
	{
		_tabs.Set( "issues", false );
		Expand( true );
	}

	public void ClearConsole( string text )
	{
		_last = null;
		_console.DeleteChildren( true );
		if ( text != "" ) SuperuserEmptyState.Add( _console, text );
	}

	public void ConsoleLines( JsonArray lines )
	{
		ClearConsole( lines.Count == 0 ? SuperuserLocale.Text( "No output from this module." ) : "" );
		for ( int i = Math.Max( 0, lines.Count - 128 ); i < lines.Count; i++ )
		{
			if ( lines[i] is not JsonValue value ) continue;
			var line = _console.AddChild( new Sandbox.UI.Label( SuperuserMenuHostRows.Value( value ), "studio-line" ) );
			line.Tokenize = false;
			_last = line;
		}
	}

	public override void Tick()
	{
		base.Tick();
		if ( _last is null || !ShowingConsole || _last.Box.Rect.Height <= 0f ) return;
		_console.ScrollIntoView( _last.Box.Rect );
		_last = null;
	}

	public void Diagnostics( List<SBDiagnostic> issues )
	{
		_issues.DeleteChildren( true );
		_issues.ScrollOffset = Vector2.Zero;
		var error = false;
		var total = Math.Min( issues.Count, 128 );
		for ( int i = 0; i < total; i++ )
		{
			var issue = issues[i];
			var row = _issues.AddChild<Sandbox.UI.Panel>( "studio-problem" );
			var warning = issue.Severity == "warning";
			if ( !warning ) error = true;
			SuperuserStatusBadge.Add( row, SuperuserLocale.Text( warning ? "Warning" : "Error" ), warning ? "warn" : "error" );
			if ( issue.File != "" && issue.Line > 0 )
			{
				var place = issue.File + ":" + issue.Line + (issue.Column > 0 ? ":" + issue.Column : "");
				SuperuserText.Clip( row.AddChild( new Sandbox.UI.Label( place, "studio-at" ) ) );
				System.Action jump = () => _jump( issue );
				row.AddEventListener( "onclick", jump );
				row.AddClass( "jump" );
			}
			row.AddChild( new Sandbox.UI.Label( issue.Message, "studio-message" ) ).Tokenize = false;
		}
		if ( total == 0 ) SuperuserEmptyState.Add( _issues, SuperuserLocale.Text( "No diagnostics" ) );
		_count.Text = total.ToString();
		_count.SetClass( "error", error );
		_count.SetClass( "warn", !error && total > 0 );
	}

	public void Failure( string message, JsonArray details )
	{
		var issues = new List<SBDiagnostic>();
		if ( details is not null )
		{
			for ( int i = 0; i < details.Count && i < 128; i++ )
			{
				if ( details[i] is not JsonObject entry ) continue;
				var issue = new SBDiagnostic();
				issue.File = SuperuserMenuHostRows.Text( entry, "file" );
				issue.Line = SuperuserMenuHostRows.Int( entry, "line" );
				issue.Column = SuperuserMenuHostRows.Int( entry, "column" );
				issue.Severity = SuperuserMenuHostRows.Text( entry, "severity" );
				issue.Message = SuperuserMenuHostRows.Text( entry, "message" );
				issues.Add( issue );
			}
		}
		if ( issues.Count == 0 )
		{
			var issue = new SBDiagnostic();
			issue.Severity = "error";
			issue.Message = message;
			issues.Add( issue );
		}
		Diagnostics( issues );
		Reveal();
	}
}
