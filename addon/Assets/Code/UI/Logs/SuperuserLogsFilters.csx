/// <summary>Tabs, free text and one-click scopes share the host query. Resetting a scope sends just one request.</summary>
public sealed class SuperuserLogsFilters
{
	const string KindMemory = "logs/kind";
	const string AdvancedMemory = "logs/advanced";
	const float TypingSeconds = 0.3f;
	SuperuserMenuLogQuery _query;
	System.Action _changed;
	Sandbox.UI.Panel _tabsHolder;
	SuperuserSegmented _tabs;
	List<string> _kinds = new List<string>();
	SuperuserTextField _search;
	SuperuserIconButton _toggle;
	SuperuserIconButton _clear;
	SuperuserIconButton _store;
	SuperuserButton _live;
	Sandbox.UI.Panel _advanced;
	SuperuserDropdown _command;
	SuperuserTextField _actor;
	SuperuserTextField _target;
	SuperuserDropdown _outcome;
	Sandbox.UI.Panel _scopes;
	SuperuserButton _anticheat;
	SuperuserButton _punishments;
	SuperuserButton _admin;
	SuperuserButton _failed;
	SuperuserButton _scope;
	SuperuserButton _action;
	string _actionCommand = "";
	int _commands = -1;
	string _searchTyped = "";
	string _actorTyped = "";
	string _targetTyped = "";
	float _typedAt = -1f;

	public SuperuserLogsFilters( Sandbox.UI.Panel body, SuperuserMenuLogQuery query, System.Action changed, System.Action live, System.Func<string, bool> keys )
	{
		_query = query;
		_changed = changed;
		_query.Kind = SuperuserUiMemory.Get( KindMemory, "all" );
		var navigation = body.AddChild<Sandbox.UI.Panel>( "logs-nav ui-nav" );
		_tabsHolder = navigation.AddChild<Sandbox.UI.Panel>( "ui-tabs hidden" );
		var actions = navigation.AddChild<Sandbox.UI.Panel>( "logs-actions ui-compact-actions" );
		System.Action toggle = () =>
		{
			var open = _advanced.HasClass( "hidden" );
			Advanced( open );
			SuperuserUiMemory.SetFlag( AdvancedMemory, open );
		};
		_toggle = actions.AddChild( new SuperuserIconButton( "filter", SuperuserLocale.Text( "More filters" ), "", toggle ) );
		System.Action clear = Clear;
		_clear = actions.AddChild( new SuperuserIconButton( "close", SuperuserLocale.Text( "Clear filters" ), "", clear ) );
		System.Action store = () => { SuperuserLogsStore.Open( body ); };
		_store = actions.AddChild( new SuperuserIconButton( "download", SuperuserLocale.Text( "Retention and export" ), "", store ) );
		_store.AddClass( "hidden" );
		_live = actions.AddChild( new SuperuserButton( "", "ghost", live ) );
		_live.AddClass( "logs-live" );
		Paused( false, 0 );

		body.AddChild( new SBExtensionTabs( "logs", navigation ) );
		_scopes = body.AddChild<Sandbox.UI.Panel>( "logs-scopes search-only" );
		_search = SuperuserSearchInput.Plain( _scopes, SuperuserLocale.Text( "Search names, Steam IDs and details" ), SuperuserLocale.Text( "Search names, Steam IDs, actions and details (/ or Ctrl+F)" ), SuperuserMenuLogQuery.MostFilter );
		_search.AddClass( "ui-page-search" );
		_search.Keys = keys;
		_anticheat = Chip( "anticheat", "Anticheat", "Flags and saved clips" );
		_punishments = Chip( "punishments", "Punishments", "Moderation actions" );
		_admin = Chip( "admin", "Admin Actions", "All admin commands" );
		_failed = Chip( "failed", "Failed/Denied", "Failed or refused actions" );
		System.Action unscope = () => { _query.AroundTicks = 0; _query.Player = ""; Apply(); };
		_scope = SuperuserFilterChip.Removable( _scopes, "", unscope );
		System.Action clearAction = () => { ResetAction(); Apply(); };
		_action = SuperuserFilterChip.Removable( _scopes, SuperuserLocale.Text( "Clear action filter" ), clearAction );
		BuildAdvanced( body );
		Advanced( SuperuserUiMemory.GetFlag( AdvancedMemory, false ) );
		Layout();
	}

	void BuildAdvanced( Sandbox.UI.Panel body )
	{
		_advanced = body.AddChild<Sandbox.UI.Panel>( "logs-filters hidden" );
		_command = _advanced.AddChild( new SuperuserDropdown() );
		_command.AddClass( "logs-command" );
		_command.Tooltip = SuperuserLocale.Text( "Command" );
		System.Action<string> picked = value => { Apply(); };
		System.Action<string> command = value => { ResetAction(); Apply(); };
		_command.Changed = command;
		_actor = Field( _advanced, "Actor", "Actor: name or Steam ID" );
		_target = Field( _advanced, "Target", "Target: name or Steam ID" );
		_outcome = _advanced.AddChild( new SuperuserDropdown() );
		_outcome.AddClass( "logs-outcome" );
		_outcome.Tooltip = SuperuserLocale.Text( "Outcome" );
		_outcome.Add( "", SuperuserLocale.Text( "Outcome" ) );
		_outcome.Add( "success", SuperuserLocale.Text( "Success" ) );
		_outcome.Add( "nochange", SuperuserLocale.Text( "No change" ) );
		_outcome.Add( "refused", SuperuserLocale.Text( "Refused" ) );
		_outcome.Add( "failed", SuperuserLocale.Text( "Failed" ) );
		_outcome.Add( "unknown", SuperuserLocale.Text( "Unknown" ) );
		_outcome.Set( "", false );
		_outcome.Changed = picked;
	}

	static SuperuserTextField Field( Sandbox.UI.Panel parent, string placeholder, string tip )
	{
		var field = SuperuserSearchInput.Plain( parent, SuperuserLocale.Text( placeholder ), SuperuserLocale.Text( tip ), SuperuserMenuLogQuery.MostFilter );
		field.AddClass( "logs-field" );
		return field;
	}

	SuperuserButton Chip( string category, string label, string tip )
	{
		System.Action pick = () =>
		{
			Kind( "all" );
			ResetAction();
			_query.Category = _query.Category == category ? "" : category;
			_command.Set( "", false );
			_outcome.Set( "", false );
			Apply();
		};
		return SuperuserFilterChip.Add( _scopes, SuperuserLocale.Text( label ), SuperuserLocale.Text( tip ), pick );
	}

	public void Focus() => _search.Focus();
	public void BindNames( SuperuserTable table ) => table.SearchNames( _search, _actor, _target );

	public void Paused( bool paused, int added )
	{
		_live.SetClass( "paused", paused );
		_live.Text = paused ? SuperuserLocale.Format( "PAUSED ({0} new)", added.ToString(), null, null ) : SuperuserLocale.Text( "LIVE" );
		_live.Tooltip = SuperuserLocale.Text( paused ? "Jump to Latest" : "Pause live updates" );
	}

	public bool Filtered() => _query.Search != "" || _query.Category != "" || _query.Player != "" || _query.AroundTicks != 0 || _query.Stream != "" || AdvancedFilter();

	public bool HasInput() => Filtered() || !string.IsNullOrEmpty( _search.Text ) || !string.IsNullOrEmpty( _actor.Text ) || !string.IsNullOrEmpty( _target.Text );

	bool AdvancedFilter() => _query.Actor != "" || _query.Target != "" || _query.Command != "" || _query.Outcome != "";

	void Advanced( bool open )
	{
		_advanced.SetClass( "hidden", !open );
		_toggle.Active = open || AdvancedFilter();
	}

	void Layout()
	{
		var commands = _query.Kind == "audit" || _query.Kind == "all";
		_command.SetClass( "hidden", !commands );
		_outcome.SetClass( "hidden", !commands );
		_toggle.Active = !_advanced.HasClass( "hidden" ) || AdvancedFilter();
		_clear.SetClass( "hidden", !Filtered() );
		SuperuserFilterChip.SetActive( _anticheat, _query.Category == "anticheat" );
		SuperuserFilterChip.SetActive( _punishments, _query.Category == "punishments" );
		SuperuserFilterChip.SetActive( _admin, _query.Category == "admin" );
		SuperuserFilterChip.SetActive( _failed, _query.Category == "failed" );
		var action = _query.Stream != "" ? SuperuserLogsRows.KindTitle( _query.Stream ) : _actionCommand;
		_action.SetClass( "hidden", action == "" );
		if ( action != "" ) _action.Text = SuperuserLocale.Text( "Action" ) + ": " + action;
		_scope.SetClass( "hidden", _query.AroundTicks == 0 && _query.Player == "" );
		if ( _query.AroundTicks > 0 )
		{
			_scope.Text = "±30s / " + SuperuserLogsTime.FilterClock( _query.AroundTicks, System.DateTime.UtcNow.Ticks );
			_scope.Tooltip = SuperuserLocale.Text( "Clear time window" ) + " / " + SuperuserLogsTime.Exact( _query.AroundTicks );
		}
		else if ( _query.Player != "" )
		{
			_scope.Text = _query.Player;
			_scope.Tooltip = SuperuserLocale.Text( "Clear player filter" );
		}
	}

	bool SameKinds( List<string> kinds )
	{
		if ( kinds.Count != _kinds.Count ) return false;
		for ( int i = 0; i < _kinds.Count; i++ ) if ( kinds[i] != _kinds[i] ) return false;
		return true;
	}

	// A changed stream list is also an access boundary: discard rows from the previous list.
	public bool Refresh( SuperuserMenuData data )
	{
		_store.SetClass( "hidden", !data.IsOwner() || data.Remote is not null );
		var commands = data.Commands();
		if ( commands.Count != _commands )
		{
			_commands = commands.Count;
			var kept = _command.Value;
			_command.ClearChoices();
			_command.Add( "", SuperuserLocale.Text( "Command" ) );
			for ( int i = 0; i < commands.Count && i < SuperuserUiLimits.MostTableRows; i++ ) _command.Add( commands[i].Name, commands[i].Name );
			_command.Set( kept, false );
		}
		var kinds = data.LogKinds();
		if ( SameKinds( kinds ) ) return false;
		_kinds.Clear();
		_tabsHolder.DeleteChildren( true );
		_tabs = _tabsHolder.AddChild( new SuperuserSegmented() );
		_tabs.AddClass( "tabs" );
		var count = 0;
		for ( int i = 0; i < kinds.Count && i < SuperuserUiLimits.MostChoices; i++ )
		{
			var kind = kinds[i];
			_kinds.Add( kind );
			// The Anticheat quick scope already selects this stream.
			if ( kind == "anticheat" && kinds.Contains( "all" ) ) continue;
			var title = SuperuserLogsRows.KindTitle( kind );
			_tabs.Add( kind, title, "", "" );
			count++;
		}
		System.Action<string> tab = Switch;
		_tabs.Changed = tab;
		_tabs.SetClass( "dense", count > 7 );
		_tabsHolder.SetClass( "hidden", count < 2 );
		_scopes.SetClass( "search-only", !kinds.Contains( "all" ) );
		_anticheat.SetClass( "hidden", !kinds.Contains( "anticheat" ) );
		if ( !kinds.Contains( "anticheat" ) && _query.Category == "anticheat" ) _query.Category = "";
		if ( _query.Stream != "" && !kinds.Contains( _query.Stream ) ) ResetAction();
		if ( !kinds.Contains( _query.Kind ) ) _query.Kind = kinds.Contains( "all" ) ? "all" : kinds.Count > 0 ? kinds[0] : "audit";
		_tabs.Set( _query.Kind, false );
		Layout();
		return true;
	}

	public void Typing()
	{
		if ( (_search.Text ?? "") != _searchTyped || (_actor.Text ?? "") != _actorTyped || (_target.Text ?? "") != _targetTyped )
		{
			Remember();
			_typedAt = RealTime.Now;
		}
		if ( _typedAt >= 0f && RealTime.Now - _typedAt >= TypingSeconds ) Apply();
	}

	void Remember()
	{
		_searchTyped = _search.Text ?? "";
		_actorTyped = _actor.Text ?? "";
		_targetTyped = _target.Text ?? "";
		_typedAt = -1f;
	}

	void Apply()
	{
		Remember();
		var commands = _query.Kind == "audit" || _query.Kind == "all";
		_query.Command = _actionCommand != "" ? _actionCommand : commands ? _command.Value : "";
		_query.Outcome = commands ? _outcome.Value : "";
		_query.Actor = _actorTyped.Trim();
		_query.Target = _targetTyped.Trim();
		_query.Search = _searchTyped.Trim();
		_query.Page = 0;
		Layout();
		_changed();
	}

	void Kind( string kind )
	{
		_query.Kind = kind;
		if ( _tabs is not null ) _tabs.Set( kind, false );
		SuperuserUiMemory.Set( KindMemory, kind );
	}

	void Switch( string kind )
	{
		Kind( kind );
		ResetAction();
		_query.Category = "";
		_query.AroundTicks = 0;
		Apply();
	}

	// Command/check ids need not be available to run in the advanced dropdown.
	public void ActionFilter( SuperuserLogLine entry )
	{
		var stream = entry.Command == "" ? entry.Kind : "";
		var same = _actionCommand == entry.Command && _query.Stream == stream;
		_actionCommand = same ? "" : entry.Command;
		_query.Stream = same ? "" : stream;
		Apply();
	}

	void ResetAction()
	{
		_query.Stream = "";
		_actionCommand = "";
	}

	void Reset()
	{
		ResetAction();
		_command.Set( "", false );
		_outcome.Set( "", false );
		_search.Text = "";
		_actor.Text = "";
		_target.Text = "";
		_query.Category = "";
		_query.Player = "";
		_query.AroundTicks = 0;
	}

	public void Clear()
	{
		Reset();
		Apply();
	}

	public void Investigate( string player, long ticks )
	{
		Reset();
		Kind( "all" );
		_query.Player = player;
		_query.AroundTicks = ticks;
		Apply();
	}

	public void OpenTarget( string id )
	{
		Reset();
		Kind( "audit" );
		_target.Text = id;
		Advanced( true );
		Apply();
	}

	public void Latest()
	{
		_query.AroundTicks = 0;
		_query.Page = 0;
		Layout();
	}
}
