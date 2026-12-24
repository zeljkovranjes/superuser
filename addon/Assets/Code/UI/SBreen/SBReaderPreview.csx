/// <summary>Preview exactly the live shell, but with local text only. No player preference, clipboard, browser or relay access.</summary>
public sealed class SBReaderPreview : Sandbox.UI.Panel
{
	public System.Action<int> Selected;
	public System.Action Closed;
	public string Url = "";
	public bool HasExternal;
	public int Delay;
	SBReaderView _view;
	int _width;
	int _height;
	float _scale;
	float _ready;

	public SBReaderPreview()
	{
		AddClass( "reader-preview" );
	}

	public void Show( SBReaderStyle style, string title, string body, string format, List<string> tabs, int selected )
	{
		DeleteChildren( true );
		_view = null;
		try { style.Validate(); }
		catch ( Exception error ) { SuperuserEmptyState.Add( this, error.Message ); return; }
		if ( tabs.Count < 1 || tabs.Count > SBPageBundle.MaximumTabs ) return;
		selected = Math.Clamp( selected, 0, tabs.Count - 1 );
		var name = SBChatText.Clean( title, 64 ).Trim();
		var tab = new SBDocumentTab( tabs[selected], Url ?? "", body, format );
		_view = new SBReaderView { Preview = true, Closed = Closed, Selected = Selected };
		_view.Build( this, style, name == "" ? "Server information" : name, tabs, selected, Delay, HasExternal || tab.Address != "" );
		_view.ShowPage( tab, true );
		_width = style.Width;
		_height = style.Height;
		_scale = 0f;
		_ready = RealTime.Now + Math.Clamp( Delay, 0, 5 );
		Fit();
	}

	void Fit()
	{
		var size = Box.Rect.Size * ScaleFromScreen;
		if ( size.x <= 0f || size.y <= 0f ) return;
		var scale = MathF.Min( 1f, MathF.Min( size.x * 0.94f / _width, size.y * 0.92f / _height ) );
		if ( _scale == scale ) return;
		_scale = scale;
		_view.Frame.SetClass( "compact", _width < 620 || _height < 460 );
		_view.Frame.Style.Set( "transform", "scale(" + SuperuserArgumentParser.Format( scale ) + ")" );
	}

	public override void Tick()
	{
		base.Tick();
		if ( _view is null || !IsVisible ) return;
		Fit();
		if ( _ready == 0f ) return;
		var remaining = Math.Max( 0, (int)MathF.Ceiling( _ready - RealTime.Now ) );
		_view.Countdown( remaining );
		if ( remaining == 0 ) _ready = 0f;
	}
}
