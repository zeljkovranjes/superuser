/// <summary>A region owns its chrome, not its script children. Each frame slot has a separate index space.</summary>
public sealed class SBWorkbenchControl
{
	SBGuiWidget _widget;
	SBGuiView _view;
	SBWorkbenchField _field;
	Sandbox.UI.Panel _chrome, _content, _heading, _split, _toolbar, _tools, _layers, _inspector, _preview, _footer;
	SBWorkbenchStage _stage;
	SBWorkbenchFooter _bar;
	Sandbox.UI.Label _title;
	SuperuserIconButton _expand;

	public static void Apply( SBGuiWidget widget, SBGuiView view )
	{
		if ( !view.Mount.App.Workbench ) { widget.Style.Display = DisplayMode.None; return; }
		if ( widget.Studio is null )
		{
			widget.Studio = new SBWorkbenchControl();
			widget.Studio.Build( widget, view );
		}
		if ( widget.Parent.HasClass( "studio-toolbar" ) )
		{
			var node = widget.Node;
			var order = node.Order;
			// Keep unrelated script actions in place, even on a retained toolbar.
			if ( node.Field == "import" || node.Field == "export" )
			{
				var step = node.Field == "import" ? 1 : -1;
				var nodes = view.Mount.Run.Tree.Ordered;
				var index = nodes.IndexOf( node ) + step;
				if ( index >= 0 && index < nodes.Count && nodes[index].Parent == node.Parent
					&& nodes[index].Field == (step == 1 ? "export" : "import") ) order += step;
			}
			widget.Style.Order = order;
		}
		else if ( widget.Style.Order is not null ) widget.Style.Order = null;
		widget.Studio.Refresh();
	}

	public static Sandbox.UI.Panel Parent( SBGuiWidget widget, SBGuiNode child )
	{
		var host = widget.Studio;
		if ( host is null ) return widget;
		if ( host._split is null ) return host._content;
		switch ( child.Text )
		{
			case "toolbar": return host._toolbar;
			case "tools": return host._tools;
			case "layers": return host._layers;
			case "inspector": return host._inspector;
			case "footer": return host._footer;
			default: return host._preview;
		}
	}

	public static float Scale( SBGuiWidget widget )
	{
		for ( Sandbox.UI.Panel at = widget; at is not null; at = at.Parent )
		{
			if ( at is SBWorkbenchStage stage ) return stage.Factor;
			if ( at is SBGuiView ) break;
		}
		return 1f;
	}

	public static Sandbox.UI.Label Literal( Sandbox.UI.Label label )
	{
		label.Tokenize = false;
		label.IsRich = false;
		return label;
	}

	void Build( SBGuiWidget widget, SBGuiView view )
	{
		_widget = widget;
		_view = view;
		var node = widget.Node;
		_chrome = widget.AddChild<Sandbox.UI.Panel>();
		if ( node.Kind == "gui.field" ) { _chrome.AddClass( "wb-control" ); return; }
		widget.AddClass( "wb-part" );
		_chrome.AddClass( "wb-" + node.Text );
		if ( node.Text == "frame" )
		{
			widget.AddClass( "wb-root" );
			_toolbar = _chrome.AddChild<Sandbox.UI.Panel>( "wb-slot" );
			_tools = _chrome.AddChild<Sandbox.UI.Panel>( "wb-slot" );
			_split = _chrome.AddChild<Sandbox.UI.Panel>( "wb-split" );
			_layers = _split.AddChild<Sandbox.UI.Panel>( "ui-card studio-panel wb-side wb-left" );
			_preview = _split.AddChild<Sandbox.UI.Panel>( "ui-card studio-panel wb-preview" );
			_inspector = _split.AddChild<Sandbox.UI.Panel>( "ui-card studio-panel wb-side wb-right" );
			_bar = _chrome.AddChild( new SBWorkbenchFooter() );
			_title = _bar.Status;
			_footer = _bar.AddChild<Sandbox.UI.Panel>( "wb-actions" );
			return;
		}
		if ( node.Text == "canvas" || node.Text == "screen" )
		{
			widget.AddClass( "wb-fill" );
			_heading = SuperuserSectionHeader.Add( _chrome, SuperuserLocale.Text( "Simulator" ) );
			System.Action expand = Expand;
			_expand = _heading.AddChild( new SuperuserIconButton( "window-maximize", SuperuserLocale.Text( "Expand simulator" ), "", expand ) );
			_stage = _chrome.AddChild( new SBWorkbenchStage( node.Text == "screen" ) );
			_content = _stage.Origin;
			_title = Literal( SuperuserText.Clip( _chrome.AddChild( new Sandbox.UI.Label( "", "wb-help" ) ) ) );
			return;
		}
		_heading = SuperuserSectionHeader.Add( _chrome, "" );
		_title = Literal( (Sandbox.UI.Label)_heading.GetChild( 0, false ) );
		if ( node.Text == "inspector" || node.Text == "layers" )
		{
			widget.AddClass( "wb-fill" );
			_content = _chrome.AddChild<Sandbox.UI.Panel>( "wb-properties ui-scroll-column" );
			_content.CanDragScroll = false;
		}
		else _content = _chrome.AddChild<Sandbox.UI.Panel>( node.Text == "section" ? "wb-stack" : node.Text == "toolbar" ? "wb-row studio-toolbar" : "wb-row" );
	}

	void Expand()
	{
		if ( !_view.Interactive || !_view.Mount.Active ) return;
		var app = _view.Mount.App;
		app.Client.ExpandWorkbench( app, _expand );
	}

	void Refresh()
	{
		var node = _widget.Node;
		if ( node.Kind == "gui.field" )
		{
			if ( _field is null || !_field.Matches( node ) )
			{
				if ( _field is not null ) _field.Delete( true );
				_field = _chrome.AddChild( new SBWorkbenchField() );
				_field.Build( _widget, _view );
			}
			_field.ShowValue();
			return;
		}
		if ( _title.Text != node.Hint )
		{
			_title.Text = node.Hint;
			if ( _stage is not null ) _title.Tooltip = node.Hint;
		}
		if ( _stage is not null ) _title.SetClass( "wb-hidden", node.Hint == "" );
		else if ( _heading is not null ) _heading.SetClass( "wb-hidden", node.Hint == "" );
		if ( _split is null ) return;
		var designs = _view.Mount.Run.Designs;
		var dirty = designs?.Info( "dirty" ) == "true";
		var draft = designs?.Info( "unpublished" ) == "true";
		_bar.Badge.Set( SuperuserLocale.Text( dirty ? "Unsaved" : draft ? "Draft" : "Saved" ), dirty || draft ? "warn" : "ok" );
		_bar.Badge.SetClass( "wb-hidden", designs is null );
		var toolbar = false;
		var tools = false;
		var layers = false;
		var inspector = false;
		var footer = false;
		foreach ( var child in _view.Mount.Run.Tree.Ordered )
		{
			if ( child.Parent != node.Id ) continue;
			switch ( child.Text )
			{
				case "toolbar": toolbar = true; break;
				case "tools": tools = true; break;
				case "layers": layers = true; break;
				case "inspector": inspector = true; break;
				case "footer": footer = true; break;
			}
		}
		_toolbar.SetClass( "wb-hidden", !toolbar );
		_tools.SetClass( "wb-hidden", !tools );
		_layers.SetClass( "wb-hidden", !layers );
		_inspector.SetClass( "wb-hidden", !inspector );
		_footer.SetClass( "wb-hidden", !footer );
		_footer.Parent.SetClass( "wb-hidden", !footer && node.Hint == "" );
		var index = layers ? 2 : 0;
		if ( _inspector.SiblingIndex != index ) _split.SetChildIndex( _inspector, index );
	}
}

public sealed class SBWorkbenchStage : Sandbox.UI.Panel
{
	public Sandbox.UI.Panel Origin { get; private set; }
	public float Factor { get; private set; } = 1f;
	bool _screen;

	public SBWorkbenchStage( bool screen )
	{
		_screen = screen;
		AddClass( "studio-stage wb-stage" );
		Origin = AddChild<Sandbox.UI.Panel>( screen ? "wb-viewport" : "wb-origin" );
	}

	public override void Tick()
	{
		base.Tick();
		if ( !_screen || !IsVisible ) return;
		var size = Box.Rect.Size * ScaleFromScreen;
		var scale = MathF.Min( size.x / 1920f, size.y / 1080f );
		if ( scale <= 0 || scale == Factor ) return;
		Factor = scale;
		Origin.Style.Set( "transform", "scale(" + SuperuserArgumentParser.Format( scale ) + ")" );
	}
}
