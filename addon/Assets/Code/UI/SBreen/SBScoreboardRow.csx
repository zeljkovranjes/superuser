/// <summary>A row belongs to one connection, not a position in a periodically re-sorted list.</summary>
public sealed class SBScoreboardRow : Sandbox.UI.Panel
{
	public Guid PlayerId;
	public string SteamId;
	public int Stamp;
	public string PlayerName = "";
	public string RankId = "";
	public string Rank = "";
	public string Team = "";
	public string Group = "";
	public bool Muted;
	SBScoreboard _board;
	SBScoreboardLayout _layout;
	SBMarkupView _template;
	Dictionary<string, Sandbox.UI.Label> _cells = new Dictionary<string, Sandbox.UI.Label>();
	SBStyledText _prefix;
	Sandbox.UI.Label _fallback;
	Sandbox.UI.Label _friend;
	Sandbox.UI.Label _mute;
	Sandbox.UI.Label _mark;
	string _raw;
	string _nameKey;
	string _search;
	int _level;
	int _ping = -1;
	int _kills = -2;
	int _deaths = -2;
	long _playtime = -1;
	double _ratio;
	string _ink;
	string _custom = "";
	bool _numeric;
	double _number;
	string _source;
	string _tagKey = "";
	bool _columns;
	bool _local;

	public SBScoreboardRow( SBScoreboard board, string id, bool local )
	{
		_board = board;
		_layout = board.Layout;
		SteamId = id;
		_local = local;
		AddClass( "sb-score-player" );
		SetClass( "local", local );
		Style.MinHeight = Length.Pixels( Math.Max( _layout.RowHeight, _layout.FontSize + 8 ) );
		if ( _layout.Theme == "custom" )
		{
			var color = SuperuserColours.Parse( _layout.RowColor ).Value;
			Style.BackgroundColor = local ? board.Ink.WithAlpha( 0.20f ) : color;
		}
		if ( _layout.Markup is null )
		{
			AddClass( "sb-score-line" );
			foreach ( var column in board.Fields ) Cell( this, column );
		}
		else
		{
			System.Func<string, string> text = Text;
			System.Action<Sandbox.UI.Panel, string> slot = Slot;
			_template = new SBMarkupView( this, _layout.Markup.Row, text, slot );
		}
		if ( _mark is null ) _mark = SuperuserIcons.Add( this, "eye-off" );
		_mark.AddClass( "sb-score-vanished" );
	}

	void Cell( Sandbox.UI.Panel parent, SBRosterColumn column )
	{
		var cell = column.Cell( parent );
		var key = column.Key;
		if ( key == "avatar" || key == "name" || key == "prefix" || key == "actions" || key == "mute" ) Slot( cell, key );
		else _cells[key] = SBScoreboard.Literal( cell, "sb-score-stat", "" );
	}

	void Slot( Sandbox.UI.Panel parent, string key )
	{
		if ( key == "avatar" )
		{
			var avatar = parent.AddChild( new SuperuserAvatar() );
			if ( !_board.Previewing ) avatar.Show( SteamId );
			else if ( _local && Connection.Local is not null ) avatar.Show( SuperuserHostState.PlayerId( Connection.Local ) );
			else avatar.ShowIcon( "person" );
		}
		else if ( key == "name" )
		{
			parent.AddClass( "sb-score-name" );
			if ( (_layout.Markup is null || _columns) && !_board.HasPrefix ) Prefix( parent );
			var name = SBScoreboard.Literal( parent, "sb-score-text", "" );
			name.Style.Set( "font-weight", _layout.Weight.ToString() );
			_cells["name"] = name;
			if ( _layout.Friends && (_layout.Markup is null || _columns) ) Slot( parent, "friend" );
			_mark = SuperuserIcons.Add( parent, "eye-off" );
		}
		else if ( key == "friend" && _layout.Friends )
		{
			_friend = SuperuserIcons.Add( parent, "star-filled" );
			_friend.AddClass( "sb-score-friend" );
			_friend.Tooltip = SuperuserLocale.Text( "Friend" );
			_friend.TooltipClass = "superuser-tooltip";
		}
		else if ( key == "prefix" ) Prefix( parent );
		else if ( key == "columns" )
		{
			_columns = true;
			parent.AddClass( "sb-score-line sb-score-columns" );
			foreach ( var column in _board.Fields ) Cell( parent, column );
		}
		else if ( key == "cells" )
		{
			parent.AddClass( "sb-score-cells" );
			foreach ( var column in _board.Fields )
			{
				var field = column.Key;
				if ( field != "name" && field != "actions" && field != "avatar" && field != "prefix" ) Cell( parent, column );
			}
		}
		else if ( key == "actions" || key == "mute" )
		{
			var action = key == "actions";
			System.Action click = () => Select( action ? "menu" : "card" );
			var button = parent.AddChild( new SuperuserButton( "", "ghost sb-score-action", click ) );
			button.AcceptsFocus = false;
			button.Tooltip = SuperuserLocale.Text( action ? "Actions" : "Player card" );
			var icon = SuperuserIcons.Add( button, action ? "more" : "mic-off" );
			if ( !action ) { _mute = icon; icon.AddClass( "sb-score-muted" ); }
		}
	}

	void Prefix( Sandbox.UI.Panel parent )
	{
		if ( _layout.Prefixes == "plain" ) return;
		if ( _layout.Prefixes == "auto" )
		{
			_prefix = parent.AddChild( new SBStyledText() );
			_prefix.AddClass( "sb-player-tag" );
		}
		_fallback = SBScoreboard.Literal( parent, "sb-score-tag", "" );
	}

	public string Text( string key )
	{
		if ( key == "name" ) return PlayerName;
		if ( key == "rank" ) return Rank;
		if ( key == "team" ) return Team;
		if ( key == "steamid" ) return SteamId;
		if ( key == "custom" ) return _custom;
		if ( key == "prefix" ) return _tagKey;
		if ( key == "ratio" ) return _kills < 0 || _deaths < 0 ? "—" : _ratio.ToString( "0.##" );
		if ( key == "kills" ) return _kills < 0 ? "—" : _kills.ToString();
		if ( key == "deaths" ) return _deaths < 0 ? "—" : _deaths.ToString();
		if ( key == "ping" ) return _ping.ToString();
		if ( key == "playtime" ) return _playtime < 3600 ? _playtime / 60 + "m" : _playtime / 3600 + "h " + _playtime / 60 % 60 + "m";
		return "";
	}

	void UpdateCell( string key )
	{
		if ( _cells.ContainsKey( key ) ) _cells[key].Text = Text( key );
	}

	public void Show( string name, string rank, int level, int ping, bool vanished, int kills, int deaths, long playtime,
		string team, bool friend, bool muted, bool dead, string source, string ink, string custom )
	{
		_mark.SetClass( "hidden", !vanished );
		SetClass( "dead", dead );
		Muted = muted;
		if ( _friend is not null ) _friend.SetClass( "hidden", !friend );
		if ( _mute is not null ) _mute.SetClass( "hidden", !muted );
		var automatic = _layout.Prefixes == "auto";
		var tagged = automatic && source != "";
		var rankColumn = _cells.ContainsKey( "rank" );
		if ( _fallback is not null ) _fallback.SetClass( "hidden", tagged || rank == "" || rankColumn || automatic && !_board.HasPrefix && RankId == SuperuserRanks.PlayerGroup );
		var identity = _raw != name || Rank != rank || Team != team || _ink != ink || _source != source || _custom != custom;
		if ( identity )
		{
			_raw = name;
			PlayerName = SBChatText.Clean( name, 96 );
			_nameKey = PlayerName.ToLowerInvariant();
			Rank = rank;
			Team = team;
			_ink = ink;
			_source = source;
			_custom = custom ?? "";
			_numeric = SuperuserArgumentParser.IsNumber( _custom );
			if ( _numeric ) _number = SuperuserArgumentParser.ReadNumber( _custom );
			_tagKey = _layout.Prefixes == "plain" ? "" : rank;
			if ( tagged )
			{
				var line = new SBTextLine( source, ink );
				var text = new StringBuilder();
				foreach ( var glyph in line.Glyphs ) text.Append( glyph.Text );
				_tagKey = text.ToString();
			}
			// Compare the visible text, not the style markup. A distinct player tag still belongs beside the name.
			if ( _prefix is not null )
			{
				var repeated = rankColumn && string.Equals( _tagKey.Trim(), rank.Trim(), System.StringComparison.OrdinalIgnoreCase );
				_prefix.Show( repeated ? "" : source, ink );
			}
			_search = _nameKey + "\n" + rank.ToLowerInvariant() + "\n" + team.ToLowerInvariant() + "\n" + SteamId
				+ "\n" + _custom.ToLowerInvariant() + "\n" + _tagKey.ToLowerInvariant();
			UpdateCell( "custom" );
			UpdateCell( "name" );
			UpdateCell( "rank" );
			UpdateCell( "team" );
			UpdateCell( "steamid" );
			var color = string.IsNullOrEmpty( ink ) ? _board.Ink : SuperuserColours.Parse( ink ) ?? _board.Ink;
			if ( rankColumn && _layout.Prefixes != "plain" ) _cells["rank"].Style.FontColor = color;
			if ( _fallback is not null )
			{
				_fallback.Text = rank;
				_fallback.Style.FontColor = color;
			}
		}
		_level = level;
		if ( _layout.Group == "rank" ) Group = RankId;
		else if ( _layout.Group == "team" ) Group = Team;
		else if ( _layout.Group == "friends" ) Group = SuperuserLocale.Text( friend ? "Friends" : "Players" );
		var score = kills != _kills || deaths != _deaths;
		var elapsed = playtime / 60 != _playtime / 60 || _playtime < 0;
		var latency = _ping != ping;
		_playtime = playtime;
		if ( elapsed ) UpdateCell( "playtime" );
		if ( latency ) { _ping = ping; UpdateCell( "ping" ); }
		if ( score )
		{
			_kills = kills;
			_deaths = deaths;
			_ratio = (double)kills / Math.Max( deaths, 1 );
			UpdateCell( "kills" );
			UpdateCell( "deaths" );
			UpdateCell( "ratio" );
		}
		if ( _template is not null && (identity || score || elapsed || latency) ) _template.Refresh();
	}

	public bool Matches( string filter ) => _search.Contains( filter );

	public int Compare( SBScoreboardRow other, string sort, bool descending )
	{
		if ( Group != other.Group ) return string.CompareOrdinal( Group, other.Group );
		var order = 0;
		if ( sort == "ping" ) order = _ping.CompareTo( other._ping );
		else if ( sort == "kills" ) order = _kills.CompareTo( other._kills );
		else if ( sort == "deaths" ) order = _deaths.CompareTo( other._deaths );
		else if ( sort == "playtime" ) order = _playtime.CompareTo( other._playtime );
		else if ( sort == "ratio" ) order = _ratio.CompareTo( other._ratio );
		else if ( sort == "team" ) order = string.CompareOrdinal( Team, other.Team );
		else if ( sort == "steamid" ) order = string.CompareOrdinal( SteamId, other.SteamId );
		else if ( sort == "custom" )
		{
			if ( _numeric != other._numeric ) order = _numeric ? -1 : 1;
			else order = _numeric ? _number.CompareTo( other._number ) : string.CompareOrdinal( _custom, other._custom );
		}
		else if ( sort == "prefix" ) order = string.CompareOrdinal( _tagKey, other._tagKey );
		else if ( sort == "rank" ) order = _level == other._level ? string.CompareOrdinal( Rank, other.Rank ) : _level.CompareTo( other._level );
		else order = string.CompareOrdinal( _nameKey, other._nameKey );
		if ( order != 0 ) return descending ? -order : order;
		var byName = string.CompareOrdinal( _nameKey, other._nameKey );
		return byName == 0 ? string.CompareOrdinal( SteamId, other.SteamId ) : byName;
	}

	void Select( string action )
	{
		if ( action != "none" && _board.Choose is not null ) _board.Choose( this, action );
	}

	protected override void OnClick( Sandbox.UI.MousePanelEvent e )
	{
		e.StopPropagation();
		Select( _layout.Left );
	}

	protected override void OnRightClick( Sandbox.UI.MousePanelEvent e )
	{
		e.StopPropagation();
		Select( _layout.Right );
	}
}
