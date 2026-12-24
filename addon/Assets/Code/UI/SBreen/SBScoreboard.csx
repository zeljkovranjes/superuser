/// <summary>Public, display-only roster. Live data and player actions are supplied by the game adapter.</summary>
public sealed class SBScoreboard : Sandbox.UI.Panel
{
	public SBScoreboardLayout Layout { get; private set; }
	public List<SBScoreboardRow> Lines = new List<SBScoreboardRow>();
	public List<SBRosterColumn> Fields = new List<SBRosterColumn>();
	public System.Action<SBScoreboardRow, string> Choose;
	public bool Previewing { get; private set; }
	public bool CloseRequested;
	public bool HasPrefix;
	public Color Ink;
	Sandbox.UI.Panel _body;
	Sandbox.UI.Label _title;
	Sandbox.UI.Label _header;
	Sandbox.UI.Label _footer;
	Sandbox.UI.Label _empty;
	SuperuserTextField _search;
	SBMarkupView _template;
	SuperuserContextMenu _demo;
	Dictionary<string, SBRosterGroup> _groups = new Dictionary<string, SBRosterGroup>();
	List<string> _gone = new List<string>();
	string _typed = "";
	string _filter = "";
	string _sort;
	bool _descending;
	int _count = -1;
	string _server;
	string _map;
	string _mapCaption;
	int _max;

	public static string Specification( SuperuserHostState state )
	{
		state.BoardLabel = "";
		state.BoardField = null;
		state.PublicBoard = null;
		state.LabelsChanged = true;
		if ( !SBOverrides.Allowed( state, "scoreboard" ) || !SBOverrides.Allowed( state, "hud" ) ) return "";
		foreach ( var instance in state.Modules.Scripts.Active )
		{
			if ( instance.Failed ) continue;
			foreach ( var spec in instance.Program.Ui )
			{
				if ( spec.Kind != "ui.scoreboard" ) continue;
				var wire = SBLayoutStore.Active( state, instance, spec );
				if ( string.IsNullOrEmpty( wire ) ) continue;
				if ( spec.Args.ContainsKey( "label" ) ) state.BoardLabel = spec.Args["label"];
				return wire;
			}
		}
		return "";
	}

	public static void Preview( Sandbox.UI.Panel parent, SBView view )
	{
		var layout = SBScoreboardLayout.From( view );
		if ( layout is null ) SuperuserEmptyState.Add( parent, SuperuserLocale.Text( "Invalid scoreboard options" ) );
		else Simulate( parent, layout, 4 );
	}

	public static SBScoreboard Simulate( Sandbox.UI.Panel parent, SBScoreboardLayout layout, int count = 12 )
	{
		layout.Validate();
		var board = parent.AddChild( new SBScoreboard( layout.Copy(), true ) );
		board.SetServer( "Sandbox", "Flatgrass", "Playing on Flatgrass", 128 );
		board.Choose = board.Inspect;
		var names = new[] { "Morgan", "Ari", "Sam", "Robin", "Emi", "River", "Alex", "Drew", "Noor", "Mika", "Sky", "Taylor" };
		for ( int i = 0; i < Math.Clamp( count, 0, 128 ); i++ )
		{
			var row = board.AddPlayer( (76561198000000000L + i).ToString(), i == 1 );
			var name = names[i % names.Length] + (i < names.Length ? "" : " " + (i / names.Length + 1));
			if ( i == 3 ) name = "Robin the Unreasonably Long Display Name";
			var rank = i == 2 ? "admin" : i % 7 == 0 ? "moderator" : "player";
			row.RankId = rank;
			var color = i == 2 ? "#f1b25e" : i % 7 == 0 ? "#78d9bf" : "#92bfff";
			row.Show( name, rank, i == 2 ? 40 : i % 7 == 0 ? 20 : 0, (37 * i + 13) % 218, false,
				(13 * i + 5) % 32, (7 * i + 2) % 21, 1820L + i * 7601L, i % 2 == 0 ? "Builders" : "Explorers",
				i % 5 == 0, i % 9 == 3, false, i == 2 ? "[gradient:#ff6161:#ffd651 speed=1]Admin[/]" : "", color, (i * 3 % 19 + 1).ToString() );
		}
		board.Arrange();
		return board;
	}

	public void ResumePreview( SBScoreboard previous )
	{
		if ( previous is null || !previous.Previewing || !Previewing ) return;
		if ( Layout.Sort == previous.Layout.Sort && previous._sorted )
		{
			_sorted = true;
			_sort = previous._sort;
			_descending = previous._descending;
			Arrows();
		}
		if ( _search is not null )
		{
			_filter = previous._filter;
			_typed = previous._typed;
			_search.Text = _typed;
		}
		if ( Layout.Group == previous.Layout.Group )
		{
			foreach ( var key in _groups.Keys )
				if ( previous._groups.ContainsKey( key ) ) _groups[key].Folded = previous._groups[key].Folded;
		}
		Arrange();
		_body.ScrollOffset = previous._body.ScrollOffset;
	}

	// Simulation has no Connection and no live dispatch, clipboard, URL or profile callbacks.
	void Inspect( SBScoreboardRow row, string action )
	{
		if ( _demo is not null && _demo.IsValid() ) _demo.Close();
		_demo = SuperuserContextMenu.OpenAt( this, Mouse.Position );
		_demo.AddPlayerHeading( "", row.PlayerName );
		_demo.AddHeading( row.Rank + " / " + row.Team + " / " + row.Text( "playtime" ) );
		if ( action != "menu" ) _demo.AddHeading( row.SteamId );
		foreach ( var key in new[] { "profile", "copy", "name", "mute", "gag", "kick", "ban", "goto", "bring", "spectate" } )
		{
			var icon = key == "profile" ? "person" : key == "copy" || key == "name" ? "copy" : key == "mute" ? "mic-off" : SuperuserPlayersText.ActionIcon( key );
			var title = key == "profile" ? "Open profile" : key == "copy" ? "Copy Steam ID" : key == "name" ? "Copy name" : key == "mute" ? "Mute" : SuperuserPlayersText.ActionName( key );
			_demo.Add( icon, SuperuserLocale.Text( title ), "", false, SuperuserLocale.Text( "Preview only" ), null );
		}
	}

	public SBScoreboard( SBScoreboardLayout layout, bool preview )
	{
		Layout = layout;
		Previewing = preview;
		Ink = SuperuserColours.Parse( layout.Accent ) ?? SBTint.Ink( layout.Accent );
		_sort = layout.Sort == "native" ? "kills" : layout.Sort;
		_descending = HighFirst( _sort );
		foreach ( var field in layout.Columns )
		{
			var column = new SBRosterColumn( field );
			if ( column.Key == "prefix" ) HasPrefix = true;
			Fields.Add( column );
		}
		if ( preview ) StyleSheet.Load( "/Code/UI/SBreen/SBScoreboard.scss" );
		AddClass( "sb-scoreboard" );
		SetClass( "preview", preview );
		SetClass( "sandbox", layout.Theme != "custom" );
		Style.Width = Length.Pixels( layout.Width );
		Style.MaxHeight = Length.Pixels( layout.Height );
		Style.FontFamily = layout.Font;
		Style.FontSize = Length.Pixels( layout.FontSize );
		Style.Set( "border-radius", layout.Radius + "px" );
		if ( layout.Border > 0 )
		{
			Style.BorderWidth = Length.Pixels( layout.Border );
			Style.BorderColor = SuperuserColours.Parse( layout.BorderColor );
		}
		if ( layout.Shadow > 0 ) Style.Set( "box-shadow", "0px 6px " + layout.Shadow + "px rgba(0,0,0,0.4)" );
		if ( layout.Blur > 0 ) Style.Set( "backdrop-filter", "blur(" + layout.Blur + "px)" );
		if ( layout.Theme == "custom" )
		{
			Style.FontColor = SuperuserColours.Parse( layout.Foreground );
			if ( layout.Gradient != "" )
			{
				var alpha = layout.Blur > 0 ? "e6" : "";
				Style.Set( "background-image", "linear-gradient(to bottom, " + layout.Background + alpha + ", " + layout.Gradient + alpha + ")" );
			}
			else Style.BackgroundColor = SuperuserColours.Parse( layout.Background ).Value.WithAlpha( layout.Blur > 0 ? 0.90f : 1f );
		}
		SetServer( "Sandbox", "", "", preview ? 128 : 0 );
		if ( layout.Markup is not null )
		{
			if ( layout.Markup.Root.Style is null || !layout.Markup.Root.Style.ContainsKey( "padding" ) )
				Style.Set( "padding", layout.Padding + "px" );
			System.Func<string, string> text = Text;
			System.Action<Sandbox.UI.Panel, string> slot = Slot;
			_template = new SBMarkupView( this, layout.Markup.Root, text, slot );
			_body = _template.Rows;
		}
		else
		{
			Slot( this, "header" );
			var section = AddChild<Sandbox.UI.Panel>( "sb-score-section" );
			section.Style.Set( "padding", layout.Padding + "px" );
			Slot( section, "search" );
			Slot( section, "columns" );
			_body = section.AddChild<Sandbox.UI.Panel>( "sb-score-body superuser-scroll" );
			Slot( this, "footer" );
		}
		_body.CanDragScroll = false;
		if ( _template is null || !_template.RowsGap ) _body.Style.RowGap = Length.Pixels( layout.Spacing );
		_empty = Literal( _body, "sb-score-empty", "" );
		if ( preview && layout.Particles ) AddChild( new SBRosterParticles( Ink ) );
	}

	public static Sandbox.UI.Label Literal( Sandbox.UI.Panel parent, string classes, string text )
	{
		var label = SuperuserText.Clip( parent.AddChild( new Sandbox.UI.Label( "", classes ) ) );
		label.Tokenize = false;
		label.IsRich = false;
		label.Text = text;
		return label;
	}

	void Slot( Sandbox.UI.Panel parent, string key )
	{
		if ( key == "header" )
		{
			var heading = parent.AddChild<Sandbox.UI.Panel>( "sb-score-heading" );
			_title = Literal( heading, "sb-score-title", "" );
			_title.Style.Set( "font-weight", Layout.Weight.ToString() );
			_header = Literal( heading, "sb-score-map", "" );
		}
		else if ( key == "search" && Layout.Search )
		{
			_search = SuperuserSearchInput.Plain( parent, SuperuserLocale.Text( "Search players" ), "", 96 );
			_search.AddClass( "sb-score-search" );
			_search.Keys = SearchKey;
		}
		else if ( key == "columns" )
		{
			var bar = parent.AddChild<Sandbox.UI.Panel>( "sb-score-line sb-score-labels" );
			var combined = Fields.Count > 1 && Layout.Columns[0] == "avatar" && Fields[1].Key == "name";
			if ( combined ) bar.AddClass( "combined-avatar" );
			for ( var i = combined ? 1 : 0; i < Fields.Count; i++ ) Fields[i].Header( bar, this );
			Arrows();
		}
		else if ( key == "footer" && Layout.Footer != "" ) _footer = Literal( parent, "sb-score-footer", "" );
	}

	public void SetServer( string server, string map, string mapCaption, int maximum )
	{
		if ( _server == server && _map == map && _mapCaption == mapCaption && _max == maximum ) return;
		_server = server;
		_map = map;
		_mapCaption = mapCaption;
		_max = maximum;
		_count = -1;
	}

	string Expand( string text ) => text.Replace( "{count}", Lines.Count.ToString() ).Replace( "{max}", _max.ToString() )
		.Replace( "{map}", _map ).Replace( "{server}", _server );

	string Text( string key )
	{
		if ( key == "title" ) return Expand( Layout.Title );
		if ( key == "server" ) return _server;
		if ( key == "map" ) return _map;
		if ( key == "count" ) return Lines.Count.ToString();
		if ( key == "max" ) return _max.ToString();
		if ( key == "header" ) return Layout.Header == "" ? _mapCaption : Expand( Layout.Header );
		return Expand( Layout.Footer );
	}

	bool SearchKey( string key )
	{
		if ( key == "escape" ) { _search.Text = ""; _search.Blur(); return true; }
		if ( key == "enter" ) { _search.Blur(); return true; }
		if ( key != "tab" || Previewing ) return false;
		CloseRequested = true;
		return true;
	}

	public override void Tick()
	{
		base.Tick();
		if ( _search is null ) return;
		if ( !Previewing && !_search.HasFocus && !SuperuserLayer.AnyOpen( Parent ) && Input.Keyboard.Pressed( "/" ) ) _search.Focus();
		if ( _typed == _search.Text ) return;
		_typed = _search.Text ?? "";
		_filter = _typed.Trim().ToLowerInvariant();
		_body.ScrollOffset = Vector2.Zero;
		Arrange();
	}

	public override void OnDeleted()
	{
		if ( _search is not null && _search.IsValid() && _search.HasFocus ) _search.Blur();
		if ( _demo is not null && _demo.IsValid() ) _demo.Close();
		base.OnDeleted();
	}

	public SBScoreboardRow AddPlayer( string id, bool local )
	{
		var line = _body.AddChild( new SBScoreboardRow( this, id, local ) );
		Lines.Add( line );
		return line;
	}

	static bool HighFirst( string key ) => key == "kills" || key == "deaths" || key == "rank" || key == "playtime" || key == "ratio";
	bool _sorted;

	public void SortBy( string key )
	{
		_descending = key == _sort ? !_descending : HighFirst( key );
		_sort = key;
		_sorted = true;
		Arrows();
		Arrange();
	}

	void Arrows()
	{
		foreach ( var field in Fields ) field.Indicate( (_sorted || Layout.Sort != "native") && field.Key == _sort, _descending, Ink );
	}

	void Toggle( string key )
	{
		var group = _groups[key];
		group.Folded = !group.Folded;
		Arrange();
	}

	// Keep the list, line instances and scroll offset across data refreshes. Only move actual sort changes.
	public void Arrange()
	{
		if ( _count != Lines.Count )
		{
			_count = Lines.Count;
			if ( _title is not null ) _title.Text = Text( "title" );
			if ( _header is not null )
			{
				_header.Text = Text( "header" );
				_header.SetClass( "hidden", _header.Text == "" );
			}
			if ( _footer is not null ) _footer.Text = Text( "footer" );
			if ( _template is not null ) _template.Refresh();
		}
		Lines.Sort( ( a, b ) => a.Compare( b, _sort, _descending ) );
		foreach ( var key in _groups.Keys ) { _groups[key].Count = 0; _groups[key].Present = false; }
		var visible = 0;
		var position = 0;
		foreach ( var line in Lines )
		{
			var match = _filter == "" || line.Matches( _filter );
			var show = match;
			var key = line.Group;
			if ( key != "" )
			{
				if ( !_groups.ContainsKey( key ) )
				{
					System.Action<string> toggle = Toggle;
					_groups[key] = _body.AddChild( new SBRosterGroup( key, toggle ) );
				}
				var group = _groups[key];
				group.Present = true;
				if ( match ) group.Count++;
				if ( match && group.Count == 1 )
				{
					group.Caption( Layout.Group == "rank" ? line.Rank : key );
					if ( group.SiblingIndex != position ) _body.SetChildIndex( group, position );
					position++;
				}
				if ( group.Folded ) show = false;
			}
			line.SetClass( "hidden", !show );
			if ( match ) visible++;
			if ( !show ) continue;
			if ( line.SiblingIndex != position ) _body.SetChildIndex( line, position );
			position++;
		}
		foreach ( var key in _groups.Keys )
		{
			var group = _groups[key];
			if ( !group.Present ) { group.Delete( true ); _gone.Add( key ); }
			else group.Refresh();
		}
		foreach ( var key in _gone ) _groups.Remove( key );
		_gone.Clear();
		_empty.SetClass( "hidden", visible > 0 );
		if ( visible == 0 ) _empty.Text = SuperuserLocale.Text( Lines.Count == 0 ? "No players online" : "No matching players" );
	}
}
