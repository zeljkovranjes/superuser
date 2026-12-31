/// <summary>Retain the actual native controls. Move surviving children before deleting obsolete parents.</summary>
public sealed class SBGuiView : Sandbox.UI.Panel
{
	public SBGuiMount Mount;
	Dictionary<string, SBGuiWidget> _widgets = new Dictionary<string, SBGuiWidget>();
	List<SBGuiWidget> _removed = new List<SBGuiWidget>();
	List<SBGuiWidget> _bound;
	SBGuiWidget _focused;
	bool _suspended;
	bool _engaged;
	public bool Typing => _focused is not null && _focused.IsValid() && _focused.Entry.HasFocus;
	public bool Interactive => !_suspended && Mount.App.InputAllowed && (Mount.App.Workbench || Mount.App.Interaction.Pointer( Mount.Run.Surface, _engaged ));
	SBGuiWidget _pending;
	double _focusUntil;
	public bool WaitingFocus => _pending is not null;
	public bool Suspended => _suspended;

	// The only selector text is a private prefix plus an already checked id. No global sheets.
	public static string Sheet( SBGuiDefinition definition )
	{
		var css = new StringBuilder( ".sgui-column,.sgui-scroll { flex-direction: column; } .sgui-scroll { overflow: scroll; } "
			+ ".sgui-row { flex-direction: row; } .sgui-grid { display: grid; } .sgui-spacer { flex-grow: 1; } "
			+ ".sgui-avatar,.sgui-image,.sgui-portrait { width: 32px; height: 32px; background-size: cover; } "
			+ ".sgui-segments { height: 12px; width: 128px; } "
			+ ".sgui-entry,.sgui-button,.sgui-toggle,.sgui-select { min-height: 28px; padding: 4px 8px; background-color: #28374a; align-items: center; } "
			+ ".sgui-button:hover,.sgui-select:hover,.sgui-toggle:hover { background-color: #3c5572; } .sgui-entry > textentry { flex-grow: 1; } "
			+ ".sgui-progress,.sgui-slider { height: 12px; width: 128px; background-color: #26384c; } .sgui-ring { width: 48px; height: 48px; } "
			+ ".sgui-fill { height: 100%; } .sgui-dot { position: absolute; width: 10%; height: 10%; border-radius: 50%; } "
			+ ".sgui-shape { width: 32px; height: 32px; background-color: white; } .sgui-line { height: 1px; } .sgui-circle { border-radius: 50%; } "
			+ ".sgui-image .md-picture,.sgui-image .md-picture-crop { width: 100%; height: 100%; overflow: hidden; } "
			+ ".sgui-image .md-picture-surface { width: 100%; height: 100%; background-size: contain; background-position: center; background-repeat: no-repeat; } "
			+ ".sgui-image .md-picture-surface.atlas { position: absolute; width: 400%; height: 400%; background-size: 100% 100%; } " );
		foreach ( var id in definition.Styles.Keys )
		{
			css.Append( ".sgui-s-" ).Append( id ).Append( "{" );
			var style = definition.Styles[id];
			foreach ( var key in style.Keys )
			{
				css.Append( key ).Append( ":" );
				if ( key == "font-family" ) css.Append( "\"" ).Append( style[key] ).Append( "\"" );
				else css.Append( style[key] );
				css.Append( ";" );
			}
			css.Append( "}" );
		}
		return css.ToString();
	}

	public SBGuiView( SBGuiMount mount )
	{
		Mount = mount;
		var spec = mount.Run.Surface;
		StyleSheet.Parse( mount.App.Css );
		Style.FlexDirection = FlexDirection.Column;
		Style.FontColor = Color.White;
		Style.FontFamily = "Superuser Sans";
		Style.FontSize = Length.Pixels( 16 );
		Style.ZIndex = spec.Order + 100;
		Style.Width = spec.Width == 0 ? Length.Percent( 100 ) : Length.Pixels( spec.Width );
		Style.Height = spec.Height == 0 ? Length.Percent( 100 ) : Length.Pixels( spec.Height );
		Style.PointerEvents = PointerEvents.None;
		if ( mount.App.Workbench )
		{
			Style.Width = Length.Percent( 100 );
			Style.Height = Length.Percent( 100 );
			Style.ZIndex = 0;
			Style.Overflow = OverflowMode.Hidden;
			return;
		}
		if ( mount.External ) return;
		Style.Position = PositionMode.Absolute;
		Style.Left = Length.Percent( spec.Left );
		Style.Top = Length.Percent( spec.Top );
		Style.MarginLeft = Length.Pixels( spec.OffsetX );
		Style.MarginTop = Length.Pixels( spec.OffsetY );
	}

	public void Drag( Rect initial, Vector2 delta, bool resize )
	{
		if ( !Interactive || Mount.External ) return;
		var limit = Parent.Box.Rect;
		var scale = ScaleFromScreen;
		var w = MathF.Min( limit.Width, MathF.Max( 96f, initial.Width + (resize ? delta.x : 0f) ) );
		var h = MathF.Min( limit.Height, MathF.Max( 64f, initial.Height + (resize ? delta.y : 0f) ) );
		var x = Math.Clamp( initial.Left - limit.Left + (resize ? 0f : delta.x), 0f, limit.Width - w );
		var y = Math.Clamp( initial.Top - limit.Top + (resize ? 0f : delta.y), 0f, limit.Height - h );
		Style.MarginLeft = Length.Pixels( 0 );
		Style.MarginTop = Length.Pixels( 0 );
		Style.Left = Length.Pixels( x * scale );
		Style.Top = Length.Pixels( y * scale );
		Style.Width = Length.Pixels( w * scale );
		Style.Height = Length.Pixels( h * scale );
	}

	public void Reconcile()
	{
		var tree = Mount.Run.Tree;
		if ( tree.Partial && _bound is not null && _bound.Count == tree.Ordered.Count )
		{
			for ( int i = 0; i < tree.Updates.Count; i++ ) _bound[tree.Updates[i].DisplayIndex].Apply();
			return;
		}
		if ( tree.Updates is not null )
		{
			_bound ??= new List<SBGuiWidget>();
			_bound.Clear();
		}
		var focus = Typing ? _focused : null;
		foreach ( var widget in _widgets.Values )
		{
			var node = widget.Node;
			if ( !tree.Nodes.ContainsKey( node.Id ) || tree.Nodes[node.Id].Serial != node.Serial && (_bound is null || tree.Nodes[node.Id].Kind != node.Kind) ) _removed.Add( widget );
			else widget.Remember();
		}
		foreach ( var old in _removed )
		{
			old.Release();
			if ( old == _pending ) _pending = null;
			if ( old.Entry is not null && old.Entry.HasFocus ) old.Entry.Blur();
			if ( old == _focused ) { _focused = null; focus = null; }
			_widgets.Remove( old.Node.Id );
		}
		foreach ( var node in tree.Ordered )
		{
			var owner = node.Parent == "" ? null : _widgets[node.Parent];
			var region = Mount.App.Workbench && owner is not null && owner.Node.Kind == "gui.region";
			Sandbox.UI.Panel parent = owner is null ? this : region ? SBWorkbenchControl.Parent( owner, node ) : owner;
			if ( !_widgets.ContainsKey( node.Id ) ) _widgets[node.Id] = parent.AddChild( new SBGuiWidget( this, node ) );
			var widget = _widgets[node.Id];
			if ( _bound is not null ) { widget.Node = node; _bound.Add( widget ); }
			if ( widget.Parent != parent ) widget.Parent = parent;
			if ( widget.SiblingIndex != node.Order && !(region && owner.Node.Text == "frame") ) parent.SetChildIndex( widget, node.Order );
			widget.Apply();
		}
		foreach ( var old in _removed ) if ( old.IsValid() ) old.Delete( true );
		_removed.Clear();
		if ( focus is not null && focus.IsValid() && !focus.Entry.HasFocus && Interactive && MayType( focus ) )
		{
			focus.Entry.Focus();
			focus.Entry.CaretPosition = focus.Node.Caret;
		}
	}

	public void Focused( SBGuiWidget widget ) => _focused = widget;

	bool Covered( SBGuiWidget field, Rect bounds )
	{
		var area = new Rect( bounds.Center.x - 12f, bounds.Center.y - 8f, 24f, 16f );
		foreach ( var mount in Mount.App.Mounts )
		{
			if ( !mount.Active || mount.Run.Surface.Order < Mount.Run.Surface.Order ) continue;
			if ( mount != Mount && mount.Run.Surface.Order == Mount.Run.Surface.Order && mount.View.SiblingIndex < SiblingIndex ) continue;
			foreach ( var other in mount.View._widgets.Values )
			{
				if ( other == field || !other.IsVisible || other.Opacity <= 0f ) continue;
				if ( other.Box is null ) return true;
				var overlap = Rect.Intersect( other.Box.Rect, area );
				if ( overlap.Width <= 0 || overlap.Height <= 0 ) continue;
				if ( mount == Mount && mount.Run.Tree.Ordered.IndexOf( other.Node ) < mount.Run.Tree.Ordered.IndexOf( field.Node ) ) continue;
				return true;
			}
		}
		return false;
	}

	// InputFocus isn't exposed to scripts. Only walk native roots on a new focus request,
	// never per keystroke. A game chat field is as authoritative as a Superuser field.
	bool Occupied()
	{
		foreach ( var owner in Mount.App.Hub.Scene.GetAllComponents<PanelComponent>() )
		{
			if ( !owner.Active || !owner.Panel.IsValid() || owner.Panel.IsDeleting ) continue;
			if ( owner.Panel.HasFocus ) return true;
			foreach ( var panel in owner.Panel.Descendants ) if ( panel.HasFocus && panel is Sandbox.UI.TextEntry ) return true;
		}
		return false;
	}

	public bool MayType( SBGuiWidget widget )
	{
		var entry = widget.Entry;
		if ( !Interactive || !entry.IsVisible || entry.IsDeleting || !Mount.Active ) return false;
		// A freshly reconciled chat entry has not had a layout pass. FocusEntry retries next frame.
		var styleAtEntry = widget.ComputedStyle;
		if ( styleAtEntry is null || entry.Box is null ) return false;
		if ( Game.IsPaused || Game.IsOnMenu || Game.IsMainMenuVisible || !entry.HasFocus && Occupied() ) return false;
		var bounds = Rect.Intersect( entry.Box.Rect, new Rect( 0, 0, Screen.Width, Screen.Height ) );
		for ( var at = widget; at is not null; at = at.Parent as SBGuiWidget )
		{
			if ( at.Box is null ) return false;
			var id = at.Node.Animation( RealTime.NowDouble );
			var style = id == "" ? null : Mount.App.Program.Gui.Styles[id];
			var inline = at.Node.Inline;
			if ( at.Node.Kind == "gui.scroll" || style is not null && style.ContainsKey( "overflow" ) && style["overflow"] != "visible"
				|| inline is not null && inline.ContainsKey( "overflow" ) && inline["overflow"] != "visible" )
				bounds = Rect.Intersect( bounds, at.Box.Rect );
		}
		return SBGuiInteraction.Visible( bounds.Width, bounds.Height, entry.Opacity, Covered( widget, bounds ),
			styleAtEntry.FontColor?.a ?? 1f, styleAtEntry.BackgroundColor?.a ?? 0f );
	}

	public void FocusEntry()
	{
		var id = Mount.Run.Focus;
		Mount.Run.Focus = null;
		if ( id == "" ) { Release(); return; }
		if ( !Mount.App.InputAllowed || Mount.App.Interaction.Dismissed ) { _pending = null; return; }
		if ( id is not null )
		{
			if ( !_widgets.ContainsKey( id ) ) { if ( Mount.Run.Pending ) Mount.Run.Focus = id; return; }
			var widget = _widgets[id];
			if ( widget.Entry is null || widget.Entry.HasFocus ) return;
			_engaged = true;
			Pointer();
			_pending = widget;
			_focusUntil = RealTime.NowDouble + 0.5;
		}
		if ( _pending is null ) return;
		if ( RealTime.NowDouble >= _focusUntil ) { Release(); return; }
		if ( !MayType( _pending ) ) return;
		_focused = _pending;
		_pending = null;
		_focused.Entry.Focus();
		_focused.Entry.CaretPosition = _focused.Entry.Text.Length;
	}

	public void Pointer()
	{
		foreach ( var widget in _widgets.Values ) widget.Pointer();
	}

	public void Release()
	{
		_engaged = false;
		_pending = null;
		if ( _focused is not null && _focused.IsValid() ) _focused.Entry.Blur();
		_focused = null;
		foreach ( var widget in _widgets.Values ) widget.Release();
		Pointer();
	}

	public void Suspend()
	{
		if ( _suspended ) return;
		_suspended = true;
		Release();
		Style.Display = DisplayMode.None;
	}

	public void Resume()
	{
		if ( !_suspended ) return;
		_suspended = false;
		Style.Display = DisplayMode.Flex;
		Pointer();
	}
}
