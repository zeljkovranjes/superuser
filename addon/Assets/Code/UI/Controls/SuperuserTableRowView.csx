/// <summary>
/// One pooled row panel of a <see cref="SuperuserTable"/>: made once with a label per column (a player column: an
/// avatar and a label; an icon column: a <see cref="SuperuserTableIconCell"/>) and handed a new row's cells as pages turn and data changes. Each label's text and each avatar
/// is set only when it differs (no rebuild, no reload, nothing made per refresh). A click selects its row, a
/// right-click asks the table for the row's menu, a double-click activates it.
/// </summary>
public sealed class SuperuserTableRowView : Sandbox.UI.Panel
{
	SuperuserTable _table;
	List<Sandbox.UI.Label> _cells = new List<Sandbox.UI.Label>();
	// Per column, the avatar of a player column (null for the others)
	List<SuperuserAvatar> _avatars = new List<SuperuserAvatar>();
	// Per column, the tone class its label has now ("" for none)
	List<string> _tones = new List<string>();
	// Per column, the icons of an icon column (null for the others, whose label is in _cells)
	List<SuperuserTableIconCell> _iconCells = new List<SuperuserTableIconCell>();
	List<System.Action<SuperuserTableRow>> _bindings;

	/// <summary>An inline action can follow its pooled slot, just like the player menu.</summary>
	public System.Action CellAction { get; set; }

	/// <summary>Optional click handler for a player cell, told the column under the pointer.</summary>
	public System.Action<int> PlayerMenu { get; set; }

	/// <summary>Optional multi-selection handler: true for a Shift range, false for a Ctrl toggle.</summary>
	public System.Action<bool> ModifiedClick { get; set; }

	/// <summary>The key of the row it shows ("" while it shows none).</summary>
	public string Key { get; private set; } = "";

	public SuperuserTableRowView( SuperuserTable table )
	{
		_table = table;
		AddClass( "table-row" );
	}

	/// <summary>
	/// Adds a cell for a column: <paramref name="width"/> UI pixels (0: it shares what is left), right-aligned for
	/// numbers; a <paramref name="player"/> cell shows an avatar before its text.
	/// </summary>
	public void AddCell( float width, bool alignRight, bool player )
	{
		if ( !player )
		{
			var outcome = _table.HeaderCell( _cells.Count ).HasClass( "outcome" );
			var cell = outcome ? AddChild<Sandbox.UI.Panel>( "outcome-cell" ) : AddChild( new Sandbox.UI.Label( "" ) );
			cell.AddClass( "table-cell" );
			SuperuserTable.SizeCell( cell, width, alignRight );
			_cells.Add( outcome ? SuperuserStatusBadge.AddCell( cell ) : cell as Sandbox.UI.Label );
			_avatars.Add( null );
			_tones.Add( "" );
			_iconCells.Add( null );
			return;
		}
		var holder = AddChild<Sandbox.UI.Panel>( "table-cell" );
		holder.AddClass( "player-cell" );
		SuperuserTable.SizeCell( holder, width, false );
		_avatars.Add( holder.AddChild( new SuperuserAvatar() ) );
		var name = holder.AddChild( new Sandbox.UI.Label( "" ) );
		name.AddClass( "player-name" );
		_cells.Add( name );
		_tones.Add( "" );
		_iconCells.Add( null );
	}

	/// <summary>The binding receives null when this slot is cleared.</summary>
	public void AddCustomCell( Sandbox.UI.Panel cell, System.Action<SuperuserTableRow> bind )
	{
		AddChild( cell ).AddClass( "table-cell" );
		_cells.Add( null );
		_avatars.Add( null );
		_tones.Add( "" );
		_iconCells.Add( null );
		if ( bind is null ) return;
		if ( _bindings is null ) _bindings = new List<System.Action<SuperuserTableRow>>();
		_bindings.Add( bind );
	}

	/// <summary>Adds a cell of state icons for an icon column, <paramref name="width"/> UI pixels wide.</summary>
	public void AddIconCell( float width )
	{
		var cell = AddChild( new SuperuserTableIconCell() );
		SuperuserTable.SizeCell( cell, width, false );
		_cells.Add( null );
		_avatars.Add( null );
		_tones.Add( "" );
		_iconCells.Add( cell );
	}

	/// <summary>Shows <paramref name="row"/> (null: none, the panel hides), on the alternate tone when <paramref name="alternate"/>.</summary>
	public void Show( SuperuserTableRow row, bool alternate, bool selected )
	{
		var key = row is null ? "" : row.Key ?? "";
		Key = key;
		SetClass( "hidden", row is null );
		SetClass( "alt", alternate );
		SetClass( "selected", selected );
		if ( _bindings is not null )
		{
			foreach ( var bind in _bindings ) bind( row );
		}
		if ( row is null ) return;
		for ( int c = 0; c < _cells.Count; c++ ) ShowCell( c, row );
	}

	// A player's picture; a named actor that is no player (a module, the server) gets a glyph instead of an empty square
	static void ShowAvatar( SuperuserAvatar avatar, string steamId, string text )
	{
		if ( steamId != "" || text == "" ) avatar.Show( steamId );
		else avatar.ShowIcon( text.StartsWith( "Module " ) ? "module" : "settings" );
	}

	public void MatchNames( string word, int column )
	{
		for ( int i = 0; i < _avatars.Count; i++ )
			if ( _avatars[i] is not null ) SuperuserText.MatchName( _cells[i], column < 0 || i == column ? word : "" );
	}

	// One cell: its text, avatar, tone and hover words, each set only when it differs
	void ShowCell( int c, SuperuserTableRow row )
	{
		var icons = _iconCells[c];
		if ( icons is not null )
		{
			icons.Set( row.CellAt( c ), row.ToneAt( c ), row.TipAt( c ) );
			return;
		}
		var label = _cells[c];
		if ( label is null ) return;
		var text = row.CellAt( c );
		if ( label.Text != text ) label.Text = text;
		var avatar = _avatars[c];
		if ( avatar is not null )
		{
			var id = row.SteamIdAt( c );
			ShowAvatar( avatar, id, text );
			avatar.Parent.SetClass( "identified", id != "" );
		}
		var tip = row.TipAt( c );
		if ( (label.Tooltip ?? "") != tip )
		{
			label.Tooltip = tip;
			label.TooltipClass = "superuser-tooltip";
		}
		var tone = row.ToneAt( c );
		if ( tone == _tones[c] ) return;
		if ( _tones[c] != "" ) label.RemoveClass( _tones[c] );
		if ( tone != "" ) label.AddClass( tone );
		_tones[c] = tone;
	}

	protected override void OnClick( Sandbox.UI.MousePanelEvent e )
	{
		base.OnClick( e );
		if ( Key == "" ) return;
		var modified = ModifiedClick;
		if ( modified is not null && (e.HasCtrl || e.HasShift) ) modified( e.HasShift );
		else if ( !OpenPlayer( e ) ) _table.RowClicked( Key );
	}

	protected override void OnRightClick( Sandbox.UI.MousePanelEvent e )
	{
		base.OnRightClick( e );
		e.StopPropagation();
		if ( Key != "" && !OpenPlayer( e ) ) _table.RowRightClicked( Key );
	}

	bool OpenPlayer( Sandbox.UI.MousePanelEvent e )
	{
		var menu = PlayerMenu;
		if ( menu is null ) return false;
		for ( int i = 0; i < _avatars.Count; i++ )
		{
			if ( _avatars[i] is null ) continue;
			var holder = _avatars[i].Parent;
			if ( !holder.HasClass( "identified" ) && !holder.HasClass( "module-link" ) ) continue;
			if ( e.Target != holder && e.Target != _cells[i] && e.Target != _avatars[i] ) continue;
			e.StopPropagation();
			_table.Select( Key );
			menu( i );
			return true;
		}
		return false;
	}

	protected override void OnDoubleClick( Sandbox.UI.MousePanelEvent e )
	{
		base.OnDoubleClick( e );
		if ( e.Target is SuperuserAction ) return;
		if ( Key != "" ) _table.RowDoubleClicked( Key );
	}
}
