/// <summary>Selection is a field value, not a command. Hover previews; Enter or a click commits.</summary>
public sealed class SuperuserAnimatedList : Sandbox.UI.Panel
{
	List<string> _values = new List<string>();
	List<Sandbox.UI.Panel> _rows = new List<Sandbox.UI.Panel>();
	int _cursor = -1;
	int _chosen = -1;
	bool _loop;
	bool _hover;
	bool _once;
	float _height = -1f;
	float _scroll = -1f;
	public string Value => _chosen < 0 ? "" : _values[_chosen];
	public System.Action<string> Changed { get; set; }

	public void Build( string items, string value, float height, bool hover, bool loop, bool once, bool disabled )
	{
		AddClass( "animated-list superuser-scroll" );
		Style.MaxHeight = Sandbox.UI.Length.Pixels( height );
		AcceptsFocus = !disabled;
		CanDragScroll = false;
		_loop = loop;
		_hover = hover;
		_once = once;
		foreach ( var item in items.Split( ';' ) )
		{
			var parts = item.Split( ',' );
			var key = parts[0].Trim();
			if ( key == "" || _values.Contains( key ) ) continue;
			var index = _rows.Count;
			var row = AddChild<Sandbox.UI.Panel>( "animated-item" );
			_values.Add( key );
			_rows.Add( row );
			if ( parts.Length > 2 && SuperuserIcons.Glyph( parts[2] ) != "" ) SuperuserIcons.Add( row, parts[2] );
			SuperuserText.Clip( row.AddChild( new Sandbox.UI.Label( parts.Length > 1 ? parts[1] : key, "list-name" ) ) );
			if ( parts.Length > 3 ) SuperuserText.Clip( row.AddChild( new Sandbox.UI.Label( parts[3], "list-note" ) ) );
			if ( key == value ) { _chosen = index; row.AddClass( "selected" ); }
			if ( !disabled ) Bind( row, index );
			if ( _rows.Count >= 64 ) break;
		}
		if ( _rows.Count == 0 ) SuperuserEmptyState.Add( this, SuperuserLocale.Text( "Nothing here yet" ) );
	}

	void Bind( Sandbox.UI.Panel row, int index )
	{
		System.Action choose = () => { Focus(); Highlight( index ); SelectRow(); };
		row.AddEventListener( "onclick", choose );
		if ( !_hover ) return;
		System.Action highlight = () => Highlight( index );
		row.AddEventListener( "onmousemove", highlight );
	}

	void Highlight( int index )
	{
		if ( _cursor == index ) return;
		if ( _cursor >= 0 ) _rows[_cursor].RemoveClass( "highlight" );
		_cursor = index;
		_rows[index].AddClass( "highlight" );
	}

	void SelectRow()
	{
		if ( _cursor < 0 || _chosen == _cursor ) return;
		if ( _chosen >= 0 ) _rows[_chosen].RemoveClass( "selected" );
		_chosen = _cursor;
		_rows[_chosen].AddClass( "selected" );
		var changed = Changed;
		if ( changed is not null ) changed( Value );
	}

	public override void OnButtonTyped( Sandbox.UI.ButtonEvent e )
	{
		var key = e.Button.ToLowerInvariant();
		var n = _rows.Count;
		if ( !AcceptsFocus || n == 0 || (key != "home" && key != "end" && key != "up" && key != "down" && key != "enter" && key != "pad_enter" && key != "space") )
		{
			base.OnButtonTyped( e );
			return;
		}
		e.StopPropagation = true;
		var index = _cursor >= 0 ? _cursor : _chosen;
		if ( key == "enter" || key == "pad_enter" || key == "space" ) { Highlight( Math.Max( 0, index ) ); SelectRow(); return; }
		if ( key == "home" ) index = 0;
		else if ( key == "end" || index < 0 && key == "up" ) index = n - 1;
		else index += key == "down" ? 1 : -1;
		Highlight( _loop ? (index + n) % n : Math.Clamp( index, 0, n - 1 ) );
		ScrollIntoView( _rows[_cursor].Box.Rect );
	}

	public override void Tick()
	{
		base.Tick();
		var view = Box.Rect;
		if ( _height == view.Height && _scroll == ScrollOffset.y ) return;
		_height = view.Height;
		_scroll = ScrollOffset.y;
		if ( _height <= 0f ) return;
		foreach ( var row in _rows )
		{
			var rect = row.Box.Rect;
			var visible = rect.Bottom > view.Top && rect.Top < view.Bottom;
			if ( visible || !_once ) row.SetClass( "in-view", visible );
		}
	}
}
