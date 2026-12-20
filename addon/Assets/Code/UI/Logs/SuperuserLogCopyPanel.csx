/// <summary>Breen exposes the native Copy event, not system clipboard writes. Focus the whole message for Ctrl+C.</summary>
public sealed class SuperuserLogCopyPanel : Sandbox.UI.Panel
{
	List<string> _messages;
	List<SuperuserMenuLogEntry> _entries;
	SuperuserPopover _popover;
	SuperuserMenuData _data;
	int _version;
	Sandbox.UI.Label _text;
	SuperuserPager _pager;

	public static void Open( Sandbox.UI.Panel origin, List<SuperuserMenuLogEntry> entries )
	{
		var popover = SuperuserPopover.At( origin, Mouse.Position );
		var panel = popover.AddChild( new SuperuserLogCopyPanel( popover, entries ) );
		panel.Show( 0 );
	}

	SuperuserLogCopyPanel( SuperuserPopover popover, List<SuperuserMenuLogEntry> entries )
	{
		_popover = popover;
		_data = SuperuserMenuSections.Data( popover );
		_version = _data.Version();
		_entries = new List<SuperuserMenuLogEntry>( entries );
		_messages = SuperuserLogCopy.Messages( entries );
		AcceptsFocus = true;
		StyleSheet.Load( "/Code/UI/Logs/SuperuserLogEvidence.scss" );
		AddClass( "log-copy" );
		AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Press Ctrl+C to copy this Discord message" ) ) ).AddClass( "log-copy-heading" );
		var body = AddChild<Sandbox.UI.Panel>( "log-copy-body superuser-scroll" );
		_text = body.AddChild( new Sandbox.UI.Label( "" ) );
		_text.AddClass( "log-copy-text" );
		_pager = AddChild( new SuperuserPager() );
		System.Action<int> turn = Show;
		_pager.Changed = turn;
	}

	void Show( int page )
	{
		_pager.Set( page, _messages.Count );
		_text.Text = _messages[page];
		_text.Parent.ScrollOffset = Vector2.Zero;
		Focus();
		_text.SetSelection( 0, _text.Text.Length );
	}

	public override void Tick()
	{
		base.Tick();
		if ( _version == _data.Version() ) return;
		_version = _data.Version();
		if ( !SuperuserLogActions.CanCopy( this, _entries ) ) _popover.Close();
	}

	public override string GetClipboardValue( bool cut ) => SuperuserLogActions.CanCopy( this, _entries ) ? _text.Text : "";
}
