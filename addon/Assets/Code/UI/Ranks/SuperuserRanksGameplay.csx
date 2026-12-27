/// <summary>Rank-aware rules from the host's permission-filtered settings snapshot. No game-wide Sandbox settings.</summary>
public sealed class SuperuserRanksGameplay : Sandbox.UI.Panel
{
	SuperuserRanksContext _context;
	SuperuserTextField _search;
	SuperuserButton _overrides;
	Sandbox.UI.Panel _scroll;
	Sandbox.UI.Panel _column;
	Sandbox.UI.Panel _note;
	SuperuserStatusMark _empty;
	SuperuserButton _clear;
	Dictionary<string, SuperuserPropertySection> _groups = new Dictionary<string, SuperuserPropertySection>();
	List<SuperuserRankRuleRow> _rows = new List<SuperuserRankRuleRow>();
	bool _own;
	string _typed = "";
	int _version = -1;
	SuperuserMenuRank _shown;

	public SuperuserRanksGameplay( SuperuserRanksContext context )
	{
		_context = context;
		AddClass( "ranks-gameplay settings-workspace" );
		var bar = AddChild<Sandbox.UI.Panel>( "settings-toolbar" );
		_search = SuperuserSearchInput.Plain( bar, SuperuserLocale.Text( "Search tools, items, limits…" ), "", SuperuserMenuQuery.MostSearch );
		_search.AddClass( "settings-search" );
		System.Action filter = () => { Search( !_own ); };
		_overrides = SuperuserFilterChip.Add( bar, SuperuserLocale.Text( "Overrides" ), "", filter );
		_scroll = AddChild<Sandbox.UI.Panel>( "gameplay-scroll superuser-scroll" );
		_scroll.CanDragScroll = false;
		_note = _scroll.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "A rank's own rules take priority over inherited rules. Select the source beside a rule to save an override or return to Inherit." ), "settings-description gameplay-note" ) );
		_column = _scroll.AddChild<Sandbox.UI.Panel>( "settings-column" );
		_empty = SuperuserEmptyState.Add( _scroll, "" );
		System.Action clear = () => { Back(); };
		_clear = SuperuserEmptyState.Action( _scroll, SuperuserLocale.Text( "Clear filters" ), clear );
	}

	// Scripts resolve list settings against the original actor's rank, even after disconnect.
	public static bool IsRule( SuperuserMenuSetting setting )
	{
		var key = setting.Key;
		if ( key == SBTrustedList.Key || SuperuserDupePolicy.ForEveryone( key ) ) return false;
		if ( key == SuperuserDupePolicy.Rule ) return true;
		// Noclip and the spawn limits, while Sandbox Extra lets ranks have their own
		if ( setting.RankRule ) return true;
		if ( key.StartsWith( "gameplay." ) ) return key != "gameplay.game_speed" && key != "gameplay.equal_rank_may_act" && key != "gameplay.defaults_revision";
		return setting.Kind == "list" && SuperuserSettingDefinition.RuleList( setting.ListUI );
	}

	public static bool MayEdit( SuperuserMenuData data, SuperuserMenuRank rank )
	{
		if ( rank is null || string.IsNullOrEmpty( rank.Id ) ) return false;
		if ( data.IsOwner() ) return true;
		return data.Has( SuperuserPermissions.RanksManage ) && rank.Id != SuperuserRanksRules.Owner
			&& Math.Max( rank.Immunity, rank.EffectiveImmunity ) < data.Immunity();
	}

	public bool Available( SuperuserMenuRank rank )
	{
		if ( MayEdit( _context.Data, rank ) )
		{
			var settings = _context.Data.Settings();
			for ( int i = 0; i < settings.Count; i++ )
				if ( IsRule( settings[i] ) ) return true;
		}
		// The parent stops pulsing a hidden tab. Drop its controls, including any settling edits, now.
		if ( _shown is not null )
		{
			_shown = null;
			ClearRows();
		}
		return false;
	}

	public void Pulse( SuperuserMenuRank rank )
	{
		var data = _context.Data;
		if ( !MayEdit( data, rank ) ) return;
		if ( _shown != rank || _version != data.SettingsVersion )
		{
			var fresh = _shown is null || _shown.Id != rank.Id;
			_shown = rank;
			_version = data.SettingsVersion;
			if ( fresh ) _scroll.ScrollOffset = Vector2.Zero;
			if ( fresh || !RefreshRows( data.Settings(), rank ) ) BuildRows( data.Settings(), rank );
			Filter();
		}
		if ( (_search.Text ?? "") != _typed ) Search( _own );
	}

	// Keep the active field, folds and scroll offset when a host snapshot changes only values.
	bool RefreshRows( List<SuperuserMenuSetting> settings, SuperuserMenuRank rank )
	{
		var index = 0;
		for ( int i = 0; i < settings.Count; i++ )
		{
			var setting = settings[i];
			if ( !IsRule( setting ) ) continue;
			if ( index == _rows.Count || !_rows[index].Refresh( rank, setting ) ) return false;
			index++;
		}
		return index == _rows.Count;
	}

	void ClearRows()
	{
		_column.DeleteChildren( true );
		_groups.Clear();
		_rows.Clear();
	}

	void BuildRows( List<SuperuserMenuSetting> settings, SuperuserMenuRank rank )
	{
		ClearRows();
		foreach ( var setting in settings )
		{
			if ( !IsRule( setting ) ) continue;
			var title = setting.Group;
			if ( SuperuserSettingDefinition.RuleList( setting.ListUI ) )
			{
				title = setting.Module;
				foreach ( var module in _context.Data.Modules() )
					if ( module.Id == setting.Module ) { title = SuperuserAddonMark.Named( module, module.Title ); break; }
			}
			if ( setting.Key.StartsWith( SuperuserSettingsFiles.LimitPrefix ) ) title = "Limits";
			if ( title == "" ) title = "Gameplay";
			if ( !_groups.ContainsKey( title ) )
			{
				var section = _column.AddChild( new SuperuserPropertySection( title, true ) );
				// Use independent folds and row resets, never the server-wide category reset.
				section.AsCategory( "ranks/gameplay", "", true );
				_groups[title] = section;
			}
			_rows.Add( SuperuserRankRuleRow.Make( _groups[title], _context, rank, setting ) );
		}
	}

	void Search( bool own )
	{
		_own = own;
		_typed = _search.Text ?? "";
		SuperuserFilterChip.SetActive( _overrides, own );
		Filter();
		_scroll.ScrollOffset = Vector2.Zero;
	}

	void Filter()
	{
		var query = _typed.Trim().ToLowerInvariant();
		var terms = query == "" ? null : query.Split( ' ' );
		var filtering = _own || terms is not null;
		foreach ( var section in _groups.Values )
		{
			section.SetClass( "searching", filtering );
			section.AddClass( "hidden" );
		}
		var any = false;
		for ( int i = 0; i < _rows.Count; i++ )
			if ( _rows[i].Show( terms, _own ) ) any = true;
		_column.SetClass( "hidden", !any );
		_note.SetClass( "hidden", !any || filtering );
		_empty.SetClass( "hidden", any );
		_clear.SetClass( "hidden", any || !filtering );
		if ( !any )
			_empty.Text = terms is not null ? SuperuserLocale.Format( "No matches for \"{0}\"", _typed, null, null )
				: SuperuserLocale.Text( _own ? "This rank has no overrides." : "No editable gameplay rules." );
	}

	const string OwnerDefault = "@owner";

	/// <summary>Whether a rule never reaches this rank: loading dupes for owners and excluded ranks.</summary>
	public static bool Unlimited( SuperuserMenuRank rank, SuperuserMenuSetting setting ) => setting.Key == SuperuserDupePolicy.Rule
		&& (rank.Id == SuperuserRanksRules.Owner || setting.Excluded.Split( ',' ).ToList().Contains( rank.Id ));

	/// <summary>The first rank with an override (including an empty list), the implicit owner exemption, or "" for the server value.</summary>
	public static string SourceRank( SuperuserMenuRank rank, SuperuserMenuSetting setting )
	{
		return setting.Override( rank.Id ) is not null ? rank.Id : InheritedRank( rank, setting );
	}

	/// <summary>The actual source after removing this rank's own override.</summary>
	public static string InheritedRank( SuperuserMenuRank rank, SuperuserMenuSetting setting )
	{
		if ( rank.Id == SuperuserRanksRules.Owner && (setting.Key == "gameplay.bypass_rules" || setting.Key == "gameplay.bypass_limits") ) return OwnerDefault;
		// Set for a rank alone, never for the ranks above it
		if ( setting.Key == SuperuserDupePolicy.Rule ) return "";
		foreach ( var id in rank.SettingRanks )
			if ( id != rank.Id && setting.Override( id ) is not null ) return id;
		return "";
	}

	public static string ValueAt( SuperuserMenuSetting setting, string source )
	{
		if ( source == OwnerDefault ) return "true";
		return source == "" ? setting.Value : setting.Override( source );
	}

	public static string SourceLabel( SuperuserRanksContext context, string rank, string source )
	{
		if ( source == OwnerDefault ) return SuperuserLocale.Text( "Owner default" );
		if ( source == "" ) return SuperuserLocale.Text( "Server" );
		if ( source == rank ) return SuperuserLocale.Text( "Override" );
		return SuperuserLocale.Format( "From {0}", context.Title( source ), null, null );
	}

	public static string Display( string value )
	{
		if ( value == "" ) return SuperuserLocale.Text( "Empty" );
		if ( value == "true" || value == "false" ) return SuperuserLocale.Text( value == "true" ? "On" : "Off" );
		return value;
	}

	public static SuperuserMenuSetting Find( SuperuserMenuData data, string key )
	{
		foreach ( var setting in data.Settings() )
			if ( setting.Key == key && IsRule( setting ) ) return setting;
		return null;
	}

	public bool Back()
	{
		if ( !_own && string.IsNullOrEmpty( _search.Text ) ) return false;
		_search.Blur();
		_search.Text = "";
		Search( false );
		return true;
	}
}
