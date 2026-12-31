/// <summary>A pass-through popover on the UI root. Only materialize the visible slice of a large effect catalog.</summary>
public sealed class SBStyleInputMenu
{
	const int Height = 48;
	const int Window = 8;
	SuperuserPopover _popup;
	Sandbox.UI.Panel _list;
	Sandbox.UI.Panel _before;
	Sandbox.UI.Panel _after;
	List<Sandbox.UI.Panel> _rows = new List<Sandbox.UI.Panel>();
	List<Sandbox.UI.Label> _names = new List<Sandbox.UI.Label>();
	List<Sandbox.UI.Label> _args = new List<Sandbox.UI.Label>();
	List<Sandbox.UI.Label> _help = new List<Sandbox.UI.Label>();
	List<SuperuserChip> _badges = new List<SuperuserChip>();
	List<Sandbox.UI.Panel> _colors = new List<Sandbox.UI.Panel>();
	List<SBTextEffectInfo> _items;
	int _top = -1;
	bool _reveal;
	string _rank;

	public int Index { get; private set; }
	public bool Open => _popup.IsOpen;
	public bool Hovered => Open && _popup.HasHovered;

	public SBStyleInputMenu( SuperuserCodeEntry entry, System.Action<int> pick )
	{
		_popup = SuperuserPopover.Below( entry );
		_popup.AddClass( "suggest-popover sb-style-suggest" );
		_popup.Layer.AddClass( "submenu-layer" );
		_popup.Gap = 4f;
		_popup.StyleSheet.Load( SBStyleInput.Sheet );
		System.Action focus = entry.FocusEditor;
		_popup.AddEventListener( "onmousedown", focus );
		_list = _popup.AddChild<Sandbox.UI.Panel>( "style-list ui-scroll-column" );
		_before = _list.AddChild<Sandbox.UI.Panel>( "style-space" );
		for ( int i = 0; i < Window; i++ )
		{
			var slot = i;
			System.Action click = () => { if ( Open ) pick( _top + slot ); };
			var row = _list.AddChild( new SuperuserButton( "", "ghost style-option", click ) );
			row.AcceptsFocus = false;
			row.Style.Height = Sandbox.UI.Length.Pixels( Height );
			_rows.Add( row );
			_colors.Add( row.AddChild<Sandbox.UI.Panel>( "style-color" ) );
			var words = row.AddChild<Sandbox.UI.Panel>( "style-words" );
			var title = words.AddChild<Sandbox.UI.Panel>( "style-title" );
			_names.Add( Label( title, "style-name" ) );
			_args.Add( Label( title, "style-args" ) );
			_help.Add( Label( words, "style-help" ) );
			_badges.Add( SuperuserStatusBadge.Add( row, "", "muted" ) );
		}
		_after = _list.AddChild<Sandbox.UI.Panel>( "style-space" );
	}

	static Sandbox.UI.Label Label( Sandbox.UI.Panel parent, string kind )
	{
		var label = SuperuserText.Clip( parent.AddChild( new Sandbox.UI.Label( "", kind ) ) );
		label.Tokenize = false;
		return label;
	}

	public void Dismiss()
	{
		_popup.Close();
	}

	public void Show( List<SBTextEffectInfo> items, string rank )
	{
		_items = items;
		_rank = rank;
		Index = 0;
		_top = -1;
		_list.ScrollOffset = Vector2.Zero;
		Update();
	}

	public void Move( int step )
	{
		Index = (Index + step + _items.Count) % _items.Count;
		_reveal = true;
		Update();
		for ( int i = 0; i < Window; i++ ) _rows[i].SetClass( "active", _top + i == Index );
	}

	public void Update()
	{
		var height = MathF.Max( 1f, Height * _list.ScaleToScreen );
		var offset = _list.ScrollOffset;
		var size = _list.Box.Rect.Height;
		if ( _reveal && size > 0f )
		{
			_reveal = false;
			var top = Index * height;
			if ( offset.y > top ) offset.y = top;
			else if ( offset.y + size < top + height ) offset.y = top + height - size;
			_list.ScrollOffset = offset;
		}
		var first = Math.Clamp( (int)(offset.y / height) - 1, 0, Math.Max( 0, _items.Count - Window ) );
		if ( _top == first ) return;
		_top = first;
		_before.Style.Height = Sandbox.UI.Length.Pixels( first * Height );
		_after.Style.Height = Sandbox.UI.Length.Pixels( Math.Max( 0, _items.Count - first - Window ) * Height );
		for ( int i = 0; i < Window; i++ )
		{
			var row = _rows[i];
			row.SetClass( "hidden", first + i >= _items.Count );
			if ( first + i >= _items.Count ) continue;
			var item = _items[first + i];
			row.SetClass( "active", first + i == Index );
			_names[i].Text = item.Name;
			_args[i].Text = item.Parameters;
			_help[i].Text = item.Description;
			_badges[i].Set( item.Category, item.Hex == "" ? "muted" : "info" );
			_colors[i].SetClass( "hidden", item.Hex == "" );
			if ( item.Hex != "" ) _colors[i].Style.BackgroundColor = SuperuserColours.Parse( item.Hex == "rank" ? _rank : item.Hex ) ?? Color.White;
		}
	}
}
