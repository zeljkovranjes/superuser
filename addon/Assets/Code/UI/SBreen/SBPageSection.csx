/// <summary>One trusted section type for every installed page or standalone sheet. Mounted only while visible.</summary>
public sealed class SBPageSection : SuperuserMenuSection
{
	SBViewWire _page;
	Sandbox.UI.Panel _body;
	SBPage _panel;
	public bool Reload { get; private set; }

	public SBPageSection( SBViewWire page ) { _page = page; }
	public override string Id() => _page.Id;
	public override string Title() => _page.Title;
	public override string Icon() => _page.Window ? "module" : SBPageActions.Icon( _page );
	public override string Permission() => _page.Arg( "perm", -1, "" );
	public override string Module() => _page.Module;
	public override int Order() => 120;

	public override void Build( Sandbox.UI.Panel body ) { _body = body; }

	public override void Shown()
	{
		_panel = _body.AddChild( new SBPage( false ) );
		Reload = false;
		_panel.Show( _page, _page.Window ? _page.WindowKey : "" );
	}

	public bool Replace( SBViewWire next )
	{
		if ( next.Snapshot == _page.Snapshot ) return false;
		var title = Title();
		var icon = Icon();
		_page = next;
		Reload = true;
		return title != Title() || icon != Icon();
	}

	// Repaint through the same section error boundary as first mount, without disturbing rail search or scroll.
	public override void Update()
	{
		if ( !Reload ) return;
		Reload = false;
		_panel.Show( _page, _panel.OpenWindow );
	}

	public override void Hidden()
	{
		if ( _panel is null ) return;
		_panel.CloseWindow();
		_panel.Delete( true );
		_panel = null;
	}
}
