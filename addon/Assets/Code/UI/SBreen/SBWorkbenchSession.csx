/// <summary>The original page stays in the menu, even when the user expands the workspace.</summary>
public sealed class SBWorkbenchSession : Sandbox.UI.Panel
{
	public string Module => _page.Module;
	public string Surface { get; private set; }
	public string Permission { get; private set; }
	public Sandbox.UI.Panel Workspace { get; private set; }
	SBViewWire _page;
	SuperuserMenuRoot _root;
	SuperuserLayer _expanded;
	SuperuserIconButton _expand;
	Sandbox.UI.Panel _notice;
	SBGuiClient _client;
	SBHub _hub;
	double _nextOpen;
	bool _preview, _shown, _allowed, _narrow;
	int _version = -1;

	public SBWorkbenchSession( SBViewWire page, SBViewWire node, bool preview )
	{
		_page = page;
		Surface = node.Surface;
		Permission = node.Arg( "perm", -1, "" );
		_preview = preview || page.Children is null || !page.Children.Contains( node ) || node.Module != page.Module;
		AddClass( "sb-workbench" );
		StyleSheet.Load( "/Code/UI/SBreen/SBWorkbench.scss" );
		_notice = AddChild<Sandbox.UI.Panel>( "wb-notice" );
		SuperuserEmptyState.Add( _notice, preview ? SuperuserLocale.Text( "Open the installed page to use this studio." ) : SuperuserLocale.Text( "Studio unavailable. Check panel permissions and visibility." ) );
		if ( _preview ) return;
		Workspace = AddChild<Sandbox.UI.Panel>( "wb-workspace wb-hidden" );
	}

	public bool Current()
	{
		if ( _preview || !IsValid || IsDeleting || !IsVisible || Parent is null || !Workspace.IsValid() || Workspace.IsDeleting ) return false;
		_root ??= SuperuserMenuSections.Root( this );
		if ( _root is null || !_root.IsValid() || !_root.IsOpen || !_root.Data.Has( Permission ) ) return false;
		var version = _root.Data.Version();
		if ( _version == version ) return _allowed;
		_version = version;
		_allowed = _page.Kind == "ui.page" && _page.Arg( "perm", -1, "" ) == Permission && SBPageActions.Current( _root.Data, _page );
		return _allowed;
	}

	public override void Tick()
	{
		base.Tick();
		if ( _preview || !Current() ) return;
		if ( _client is null && RealTime.NowDouble >= _nextOpen )
		{
			_nextOpen = RealTime.NowDouble + 0.25;
			if ( _hub is null || !_hub.IsValid() || _hub.GameObject.IsDestroyed ) _hub = SBHub.Find();
			if ( _hub is not null && _hub.Gui.OpenWorkbench( this ) ) _client = _hub.Gui;
		}
		if ( !_shown ) return;
		var width = Workspace.Box.Rect.Width * Workspace.ScaleFromScreen;
		var narrow = width > 0f && width < 780f;
		if ( narrow == _narrow ) return;
		_narrow = narrow;
		SetClass( "wb-narrow", narrow );
		Workspace.SetClass( "wb-narrow", narrow );
	}

	public void Display( bool show )
	{
		if ( _shown == show || !IsValid || IsDeleting ) return;
		_shown = show;
		if ( !show )
		{
			if ( _expanded is not null && _expanded.IsValid() ) _expanded.Close();
			SuperuserMenuSections.ReleaseKeys( Workspace );
			foreach ( var panel in Workspace.Descendants ) if ( panel is SBWorkbenchField field ) field.CloseDialogs();
		}
		Workspace.SetClass( "wb-hidden", !show );
		_notice.SetClass( "wb-hidden", show );
	}

	public void Unavailable()
	{
		_client = null;
		Display( false );
	}

	public void Expand( SuperuserIconButton button )
	{
		if ( !_shown || !Current() ) return;
		if ( _expanded is not null ) { _expanded.Close(); return; }
		_expanded = SuperuserLayer.Open( this, true );
		_expanded.StyleSheet.Load( "/Code/UI/SBreen/SBWorkbench.scss" );
		_expanded.RememberFocus();
		_expanded.ScrimCloses = false;
		Workspace.Parent = _expanded;
		Workspace.AddClass( "studio-expanded" );
		_expand = button;
		button.SetIcon( "window-restore" );
		button.Rename( SuperuserLocale.Text( "Return to page" ) );
		System.Action restore = () =>
		{
			_expanded = null;
			if ( !IsValid || IsDeleting ) return;
			Workspace.Parent = this;
			Workspace.RemoveClass( "studio-expanded" );
			if ( !_expand.IsValid() ) return;
			_expand.SetIcon( "window-maximize" );
			_expand.Rename( SuperuserLocale.Text( "Expand simulator" ) );
		};
		_expanded.Closed = restore;
	}

	public override void OnDeleted()
	{
		_client?.CloseWorkbench( this );
		if ( _expanded is not null && _expanded.IsValid() ) _expanded.Close();
		base.OnDeleted();
	}
}
