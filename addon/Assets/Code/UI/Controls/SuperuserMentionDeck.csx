/// <summary>Local multi-select. Only IDs from the declared choices can enter a command argument.</summary>
public sealed class SuperuserMentionDeck : Sandbox.UI.Panel
{
	List<SuperuserSuggestion> _choices = new List<SuperuserSuggestion>();
	List<string> _selected = new List<string>();
	SuperuserSuggestField _input;
	Sandbox.UI.Panel _chips;
	int _max;
	bool _disabled;
	public string Value => string.Join( ",", _selected );
	public System.Action<string> Changed { get; set; }

	public void Build( string items, string initial, string placeholder, int maximum, bool showType, bool disabled )
	{
		AddClass( "mention-deck" );
		_max = maximum;
		_disabled = disabled;
		var ids = new HashSet<string>();
		foreach ( var row in items.Split( ';' ) )
		{
			var parts = row.Split( ',' );
			var id = parts[0].Trim();
			if ( id == "" || id.Length > 96 || !ids.Add( id ) ) continue;
			var type = parts.Length > 2 ? parts[2] : "";
			var item = new SuperuserSuggestion();
			item.Key = id;
			item.Name = parts.Length > 1 ? parts[1] : id;
			item.Sub = showType ? type : "";
			item.Icon = type == "document" ? "inbox" : type == "agent" ? "module" : "person";
			_choices.Add( item );
			if ( _choices.Count == 128 ) break;
		}
		_chips = AddChild<Sandbox.UI.Panel>( "mention-chips" );
		_input = AddChild( new SuperuserSuggestField( placeholder ) );
		_input.Limit( 96 );
		_input.PassOutsideClicks = true;
		System.Action<string> query = Ask;
		_input.Asked = query;
		System.Action<SuperuserSuggestion> pick = Pick;
		_input.Picked = pick;
		foreach ( var id in initial.Split( ',' ) )
		{
			if ( _selected.Count >= _max ) break;
			foreach ( var item in _choices ) if ( item.Key == id && !_selected.Contains( id ) ) Pick( item );
		}
		Refresh();
	}

	void Ask( string query )
	{
		if ( _disabled || _selected.Count >= _max ) return;
		var name = query.Trim().ToLowerInvariant();
		if ( name.StartsWith( "@" ) ) name = name.Substring( 1 );
		var matches = new List<SuperuserSuggestion>();
		foreach ( var item in _choices )
		{
			if ( _selected.Contains( item.Key ) ) continue;
			if ( item.Name.ToLowerInvariant().Contains( name ) || item.Key.ToLowerInvariant().Contains( name ) || item.Sub.ToLowerInvariant().Contains( name ) ) matches.Add( item );
			if ( matches.Count == 12 ) break;
		}
		_input.Show( query, matches );
	}

	void Pick( SuperuserSuggestion item )
	{
		if ( _selected.Count >= _max || _selected.Contains( item.Key ) ) return;
		_selected.Add( item.Key );
		SuperuserButton chip = null;
		System.Action remove = () =>
		{
			if ( _disabled || !_selected.Remove( item.Key ) ) return;
			chip.Delete( true );
			Refresh();
			_input.FocusField();
		};
		chip = SuperuserTagPill.Add( _chips, "@" + item.Name, "config", remove );
		if ( !_disabled ) SuperuserIcons.Add( chip, "close" );
		Refresh();
		if ( Changed is not null && _selected.Count < _max ) _input.FocusField();
	}

	void Refresh()
	{
		_chips.SetClass( "hidden", _selected.Count == 0 );
		_input.SetClass( "hidden", _selected.Count >= _max || _disabled && _selected.Count > 0 );
		var changed = Changed;
		if ( changed is not null ) changed( Value );
	}
}
