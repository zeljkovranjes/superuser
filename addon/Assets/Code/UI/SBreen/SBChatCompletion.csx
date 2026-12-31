/// <summary>Local suggestions for the focused chat entry. Accepting a row only edits the draft.</summary>
public sealed class SBChatCompletion
{
	SBChatView _view;
	SuperuserMenu _menu;
	SuperuserMenuData _data;
	List<SuperuserCommandDescriptor> _catalog = new List<SuperuserCommandDescriptor>();
	int _version = -1;
	bool _staff;
	SBChatCompletionPlayers _players;
	SBChatCompletionPlayers _suggested;
	Dictionary<string, Connection> _visible = new Dictionary<string, Connection>();
	int _labels;
	int _count;
	string _hidden;
	string _seers;
	SBChatCompletionPlan _plan;
	string _text;
	int _caret;
	bool _dismissed;
	Sandbox.UI.Label _content;
	Sandbox.UI.Label _measure;
	Sandbox.UI.Panel _popup;
	Sandbox.UI.Panel _list;
	List<Sandbox.UI.Panel> _rows = new List<Sandbox.UI.Panel>();
	int _selected;
	float _top;
	float _height;

	public SBChatCompletion( SBChatView view )
	{
		_view = view;
		foreach ( var child in view.Entry.Children )
			if ( child is Sandbox.UI.Label label && child.HasClass( "content-label" ) ) _content = label;
		if ( view.HasClass( "completion-styled" ) ) return;
		view.StyleSheet.Load( "/Code/UI/Controls/SuperuserSuggestField.scss" );
		view.StyleSheet.Load( "/Code/UI/SBreen/SBChatCompletion.scss" );
		view.AddClass( "completion-styled" );
	}

	bool PlayersChanged() => _players is null || _count != Connection.All.Count || _labels != _view.Host.LabelVersion
		|| _hidden != _view.Host.Vanished || _seers != _view.Host.VanishSeers;

	// Non-staff also have chat, but no access to the menu's private player records. Use only visible connections
	// and public tags, just as the scoreboard does. Rebuild on roster changes, not while moving the highlight.
	void Roster()
	{
		if ( !PlayersChanged() ) return;
		var host = _view.Host;
		_count = Connection.All.Count;
		_labels = host.LabelVersion;
		_hidden = host.Vanished;
		_seers = host.VanishSeers;
		host.PlayerTags.Read( host.Ranks );
		_players = new SBChatCompletionPlayers();
		_visible.Clear();
		foreach ( var player in Connection.All )
		{
			if ( _visible.Count >= SuperuserArgumentParser.MaximumOnlinePlayers ) break;
			var id = SuperuserHostState.PlayerId( player );
			if ( id is null || !host.Vanish.CanSee && host.Vanish.IsVanished( id ) ) continue;
			_visible[id] = player;
			_players.Add( id, player.DisplayName );
		}
	}

	public Connection Mention( string text, int start )
	{
		if ( !_view.Host.IsValid() ) return null;
		Roster();
		var id = _players.Mention( text, start );
		return id == "" ? null : _visible[id];
	}

	public int MentionLength( string text, int start )
	{
		if ( !_view.Host.IsValid() ) return 0;
		Roster();
		return _players.MentionLength( text, start );
	}

	public bool ContainsFocus() => _popup is not null && (_popup.HasHovered || _popup.HasFocus);

	public void Close()
	{
		Hide();
		_plan = null;
		_suggested = null;
		_text = null;
		_dismissed = false;
	}

	void Hide()
	{
		if ( _popup is null ) return;
		_popup.Delete( true );
		_popup = null;
		_list = null;
		_rows.Clear();
		_height = 0;
	}

	bool Enabled() => _view.Typing && !_view.Previewing && !_view.Muted && _view.Layout.Completion && _view.Host.IsValid();

	public void Tick()
	{
		if ( !Enabled() || !_view.Entry.HasFocus )
		{
			if ( _text is not null ) Close();
			return;
		}
		Lookup();
		if ( _popup is not null ) Position();
	}

	// The host replaces the entire command list when rights or module registrations change. Other menu updates
	// (log messages, ping, etc.) need not rebuild an open list. A rank query also listens for its page replies.
	bool CatalogChanged()
	{
		if ( !_menu.IsValid() ) _menu = _view.Host.Scene.Get<SuperuserMenu>();
		var data = _menu.IsValid() ? _menu.Data : null;
		var version = data is null ? -1 : data.Version();
		if ( data == _data && _version == version ) return false;
		_version = version;
		if ( data is not null && data == _data && data.IsAdmin() == _staff && data.Commands().Count > 0 && _catalog.Count > 0
			&& data.Commands()[0] == _catalog[0] ) return _plan is not null && _plan.Kind == "rank";
		_data = data;
		_catalog.Clear();
		if ( data is null ) return true;
		_staff = data.IsAdmin();
		_catalog.AddRange( data.Commands() );
		// Chat can open the menu, but only the command bar can rebind its key.
		if ( _staff && _catalog.Count < SuperuserCompletion.MaximumCommands )
			_catalog.Add( new SuperuserCommandDescriptor( SuperuserMenuCommand.Name, SuperuserPermissions.Help, "Open the admin menu.", SuperuserExecutionPolicy.ReadOnly ) );
		return true;
	}

	// TextEntry counts graphemes. The parser and the network length limit count UTF-16 code units.
	Sandbox.UI.Label Measure( string text )
	{
		if ( _measure is null )
		{
			_measure = _view.AddChild( new Sandbox.UI.Label() );
			_measure.Style.Display = Sandbox.UI.DisplayMode.None;
			_measure.Tokenize = false;
			_measure.IsRich = false;
		}
		_measure.Text = text;
		return _measure;
	}

	int Offset()
	{
		var length = _view.Entry.TextLength;
		if ( _caret >= length ) return _text.Length;
		if ( _caret <= 0 || length == _text.Length ) return _caret;
		var measure = Measure( _text );
		// A hidden label has no selection renderer; slice by native text elements instead.
		measure.RemoveText( _caret, length - _caret );
		return measure.Text.Length;
	}

	void Lookup()
	{
		var entry = _view.Entry;
		var text = entry.Text ?? "";
		var caret = entry.CaretPosition;
		var changed = _text != text || _caret != caret;
		if ( !changed && _dismissed ) return;
		if ( text == "" || caret <= 0 || _content is not null && _content.HasSelection() ) { if ( _text is not null ) Close(); return; }
		var command = text[0] == '!' || text[0] == '/' || char.IsWhiteSpace( text[0] );
		var catalog = command && CatalogChanged();
		if ( !changed && !catalog && (_suggested is null || _suggested == _players && !PlayersChanged()) ) return;
		_dismissed = false;
		_text = text;
		_caret = caret;
		Hide();
		_plan = null;
		_suggested = null;
		if ( !command && !text.Contains( '@' ) && !text.Contains( ':' ) ) return;
		_plan = new SBChatCompletionPlan( text, Offset(), _catalog );
		if ( _plan.Kind == "emote" ) _plan.Emotes( SBChatTray.Emotes() );
		else if ( _plan.Kind == "player" || _plan.Kind == "mention" ) { Roster(); _suggested = _players; _plan.Players( _players ); }
		else if ( _plan.Kind == "rank" ) Ranks();
		if ( _plan.Values.Count > 0 ) Show();
	}

	void Ranks()
	{
		if ( !_data.Has( SuperuserPermissions.RanksManage ) && !_data.Has( SuperuserPermissions.PermissionsExplain ) && !_data.IsOwner() ) return;
		var query = SuperuserRanksRules.Query( "ranks", "", "", 0 );
		while ( query.Page * SuperuserMenuPage.PageSize < SuperuserRanksRules.MostRanks )
		{
			var page = _data.Page( query );
			if ( page.State != "ok" || !page.Sent ) return;
			foreach ( var item in page.Items )
			{
				var rank = item as SuperuserMenuRank;
				if ( rank is null || _plan.Command.Name == "rank" && SuperuserRanksRules.AssignRefusal( _data, rank ) != "" ) continue;
				if ( !rank.Id.StartsWith( _plan.Typed ) && !rank.Title.ToLowerInvariant().StartsWith( _plan.Typed ) ) continue;
				_plan.Values.Add( rank.Id );
				if ( _plan.Values.Count >= SuperuserCompletion.MaximumSuggestions ) return;
			}
			query.Page++;
			if ( query.Page >= page.Pages ) break;
		}
	}

	void Show()
	{
		_selected = 0;
		_popup = _view.AddChild<Sandbox.UI.Panel>( "superuser-popover sb-chat-completion suggest-popover" );
		System.Action focus = () => _view.Entry.Focus();
		_popup.AddEventListener( "onmousedown", focus );
		var header = _popup.AddChild<Sandbox.UI.Panel>( "ui-action-row completion-header" );
		Label( header, _plan.Usage, "completion-usage" );
		Label( header, SuperuserLocale.Text( "Tab or Enter to pick" ), "completion-keys" );
		_list = _popup.AddChild<Sandbox.UI.Panel>( "suggest-list superuser-scroll" );
		_list.CanDragScroll = false;
		for ( int i = 0; i < _plan.Values.Count; i++ ) AddRow( i, _plan.Values[i] );
		_rows[0].AddClass( "highlight" );
		Position();
	}

	static void Label( Sandbox.UI.Panel parent, string text, string style )
	{
		var label = parent.AddChild( new Sandbox.UI.Label( "", style ) );
		label.IsRich = false;
		label.Tokenize = false;
		label.Text = text;
		SuperuserText.Clip( label );
	}

	void AddRow( int index, string value )
	{
		var row = _list.AddChild<Sandbox.UI.Panel>( "suggest-row" );
		_rows.Add( row );
		var name = value;
		var detail = _plan.Help;
		var kind = _plan.Kind;
		if ( kind == "player" || kind == "mention" )
		{
			row.AddChild( new SuperuserAvatar() ).Show( value );
			name = (kind == "mention" ? "@" : "") + _players.Name( value );
			detail = _view.Host.PlayerTags.Title( value ) + "   " + value;
		}
		else if ( kind == "emote" )
		{
			SBChatTray.DrawEmote( row.AddChild<Sandbox.UI.Panel>( "completion-emote" ), value );
			name = ":" + value + ":";
		}
		else
		{
			SuperuserIcons.Add( row, kind == "command" ? "code" : "chevron-right" ).AddClass( "suggest-icon" );
			if ( kind == "command" )
			{
				var command = _catalog.First( item => item.Answers( value ) );
				name = _text.TrimStart()[0] + value + command.Syntax().Substring( command.Name.Length );
				detail = command.Description;
			}
			else if ( kind == "duration" ) detail = SuperuserCommandCompleter.Words( value );
		}
		var words = row.AddChild<Sandbox.UI.Panel>( "suggest-words" );
		Label( words, name, "suggest-name" );
		if ( detail != "" ) Label( words, detail, "suggest-sub" );
		var plan = _plan;
		System.Action pick = () => Pick( plan, index );
		row.AddEventListener( "onclick", pick );
	}

	// Prefer the input's upper edge. At the top of the screen, flip only if even one row wouldn't fit.
	void Position()
	{
		var bar = _view.Entry.Parent.Box.Rect;
		var scale = _view.ScaleFromScreen;
		var screen = _view.Parent.Box.Rect;
		var above = (bar.Top - screen.Top) * scale - 12f;
		var below = (screen.Bottom - bar.Bottom) * scale - 12f;
		var flip = above < 80f && below > above;
		// The 24px usage row, an 8px gap and the popover's two 12px insets.
		var height = MathF.Min( 56f + 44f * Math.Min( _rows.Count, 5 ), MathF.Max( 0f, flip ? below : above ) );
		var top = (flip ? bar.Bottom : bar.Top) - _view.Box.Rect.Top;
		top = top * scale + (flip ? 4f : -height - 4f);
		if ( top == _top && height == _height ) return;
		_top = top;
		_height = height;
		_popup.Style.Height = _popup.Style.MaxHeight = Sandbox.UI.Length.Pixels( height );
		_popup.Style.Top = Sandbox.UI.Length.Pixels( top );
	}

	public bool Key( string key )
	{
		if ( key != "up" && key != "down" && key != "enter" && key != "pad_enter" && key != "tab" && key != "escape" ) return false;
		if ( !Enabled() || !_view.Entry.HasFocus ) return false;
		var open = _popup is not null;
		// Typed events can arrive before the next Tick. Never pick a stale row or submit through a closing list.
		Lookup();
		if ( _popup is null ) return open;
		if ( key == "escape" )
		{
			SuperuserEscape.Take();
			Hide();
			_dismissed = true;
		}
		else if ( key == "up" || key == "down" )
		{
			_rows[_selected].RemoveClass( "highlight" );
			_selected = (_selected + _rows.Count + (key == "up" ? -1 : 1)) % _rows.Count;
			_rows[_selected].AddClass( "highlight" );
			var rect = _rows[_selected].Box.Rect;
			var window = _list.Box.Rect;
			var offset = _list.ScrollOffset;
			if ( rect.Top < window.Top ) offset.y -= window.Top - rect.Top;
			else if ( rect.Bottom > window.Bottom ) offset.y += rect.Bottom - window.Bottom;
			_list.ScrollOffset = offset;
		}
		else Pick( _plan, _selected );
		return true;
	}

	void Pick( SBChatCompletionPlan plan, int index )
	{
		if ( !Enabled() || _popup is null || plan != _plan ) return;
		Lookup();
		if ( plan != _plan ) return;
		var value = plan.Values[index];
		var insert = value;
		if ( plan.Kind == "player" ) insert = SuperuserCommandLine.Quote( _players.Target( value ) );
		else if ( plan.Kind == "mention" ) insert = "@" + _players.Target( value );
		else if ( plan.Kind == "emote" ) insert = SBChatTray.Emote( value );
		var entry = _view.Entry;
		var text = plan.Replace( insert );
		entry.Focus();
		if ( text.Length > entry.MaxLength )
		{
			_view.Hint( SuperuserLocale.Text( "Shorten your message before sending." ) );
			return;
		}
		if ( plan.Kind == "emote" ) SBChatTray.Used( value );
		Close();
		entry.Text = text;
		entry.CaretPosition = plan.After == text.Length ? entry.TextLength : entry.TextLength == text.Length ? plan.After : Measure( text.Substring( 0, plan.After ) ).TextLength;
		if ( plan.After < text.Length )
		{
			// Don't immediately offer to overwrite the next argument of an already composed line.
			_text = text;
			_caret = entry.CaretPosition;
			_dismissed = true;
		}
	}
}
