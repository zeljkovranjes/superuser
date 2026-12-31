/// <summary>Only the draft changes here. The native command form resolves and checks it again on review.</summary>
public sealed class SBPanelInput : Sandbox.UI.Panel
{
	SBPage _page;
	string _kind;
	string _label;
	string _bind;
	string _last;
	bool _preview;
	SuperuserCommandField _field;
	SuperuserTextField _entry;
	Sandbox.UI.Label _error;
	SuperuserMenuData _data;
	int _version = -1;
	SuperuserDropdown _ranks;
	SuperuserMenuQuery _query;
	List<SuperuserMenuPage> _pages;
	List<string> _shown;
	int _stamp = -1;
	int _access = -1;

	public void Build( SBPage page, SBViewWire node, bool preview )
	{
		_page = page;
		_kind = node.Kind;
		_label = node.Label;
		_preview = preview;
		_bind = node.Arg( "bind", -1, "" );
		if ( !preview ) _data = SuperuserMenuSections.Data( this );
		AddClass( "sb-field sb-panel-input" );
		SuperuserText.Clip( AddChild( new Sandbox.UI.Label( _label, "sb-field-label" ) ) );
		var initial = node.Arg( "value", -1, "" );
		if ( _kind == "ui.rankPicker" )
		{
			_ranks = AddChild( new SuperuserDropdown() );
			_ranks.SearchById = true;
			_ranks.Placeholder = SuperuserLocale.Text( "Select rank" );
			_ranks.Set( "", false );
			System.Action<string> changed = SetValue;
			_ranks.Changed = changed;
			_query = SuperuserRanksRules.Query( "ranks", "", "", 0 );
			_pages = new List<SuperuserMenuPage>();
			_shown = new List<string>();
		}
		else if ( _kind == "ui.date" )
		{
			_entry = SuperuserSearchInput.Plain( this, "YYYY-MM-DD", "", 10 );
			_entry.Text = initial;
			_entry.ReadOnly = preview;
		}
		else if ( _kind == "ui.keyBind" )
		{
			_entry = SuperuserSearchInput.Plain( this, "Press a key", SuperuserLocale.Text( "Click, then press a key. Escape cancels." ), 24 );
			_entry.ReadOnly = true;
			_entry.AddClass( "menu-key-field" );
			if ( !preview && initial != "" && !SBBindClient.Available( initial ) ) initial = "";
			_entry.Text = SuperuserMenuKey.Label( initial );
			System.Func<string, bool> keys = Key;
			_entry.Keys = keys;
		}
		else MakeCommandField( initial );
		_error = AddChild( new Sandbox.UI.Label( "", "sb-panel-error hidden" ) );
		SetValue( initial );
		if ( preview ) AddClass( "sb-passive" );
	}

	void MakeCommandField( string initial )
	{
		// Draft keys are not command argument names (e.g. token_life must not trigger secret entry).
		var argument = _kind == "ui.duration" ? SuperuserArgumentDescriptor.Duration( "value", _label )
			: SuperuserArgumentDescriptor.Player( "value", _label, SuperuserTargetPolicy.OnlinePlayer );
		System.Action changed = () => { Check(); };
		_field = AddChild( new SuperuserCommandField( "", argument, changed, changed ) );
		if ( initial != "" ) _field.Restore( initial );
	}

	bool Key( string button )
	{
		if ( _preview ) return true;
		var key = SuperuserMenuKey.Normalize( button );
		if ( key == "escape" ) SuperuserEscape.Take();
		else if ( !SBBindClient.Available( key ) )
		{
			SuperuserToasts.Show( this, "That key is reserved. Pick another key.", "warn", "", null );
			return true;
		}
		else SetValue( key );
		_entry.Blur();
		_entry.Text = SuperuserMenuKey.Label( _last );
		return true;
	}

	void SetValue( string value )
	{
		_last = value;
		_page.SetPanelValue( _bind, value );
	}

	public bool CanReview()
	{
		if ( Check() ) return true;
		// Changing tabs or folding a group is not an edit. Only an unmatched ui.when omits the field.
		var parent = Parent;
		for ( int i = 0; i < SuperuserUiLimits.MostDepth && parent is not null && parent is not SBPage; i++ )
		{
			if ( parent is SBPanelCondition condition && condition.Omitted() ) return true;
			parent = parent.Parent;
		}
		if ( !IsVisible ) SuperuserToasts.Show( this, _label + ": " + _error.Text, "warn", "", null );
		return false;
	}

	bool Check()
	{
		if ( _preview || _kind == "ui.rankPicker" || _kind == "ui.keyBind" ) return true;
		var raw = _field is null ? _entry.Text ?? "" : _field.Typed();
		var error = "";
		if ( raw != "" )
		{
			if ( _kind == "ui.playerPicker" && SuperuserLogActions.Online( _data, raw ) is null ) error = "Select an online player.";
			if ( _kind == "ui.duration" && SuperuserDuration.Parse( raw ) is null ) error = "Use a positive duration (30m, 2h, 7d) or perm.";
			if ( _kind == "ui.date" && !SBPanelRules.Date( raw ) ) error = "Enter a valid date as YYYY-MM-DD.";
		}
		var valid = error == "";
		if ( _error.Text != error ) _error.Text = error;
		_error.SetClass( "hidden", valid );
		SetValue( valid ? raw : "" );
		return valid;
	}

	bool SameRanks()
	{
		var i = 0;
		foreach ( var page in _pages )
			foreach ( var item in page.Items )
			{
				if ( item is not SuperuserMenuRank rank ) continue;
				if ( i == _shown.Count || _shown[i] != rank.Id || _shown[i + 1] != SuperuserRanksRules.Title( rank ) ) return false;
				i += 2;
			}
		return i == _shown.Count;
	}

	void RankList()
	{
		if ( _access != _data.ViewerVersion )
		{
			_access = _data.ViewerVersion;
			_stamp = -1;
			_shown.Clear();
			_ranks.ClearChoices();
			_ranks.Set( "", true );
		}
		if ( !_data.Has( SuperuserPermissions.RanksManage ) && !_data.Has( SuperuserPermissions.PermissionsExplain ) )
		{
			_ranks.SetClass( "disabled", true );
			return;
		}
		_pages.Clear();
		var count = 1;
		var stamp = 0;
		for ( int i = 0; i < count && i * SuperuserMenuPage.PageSize < SuperuserRanksRules.MostRanks; i++ )
		{
			_query.Page = i;
			var page = _data.Page( _query );
			if ( page.State == "failed" )
			{
				_error.Text = page.Problem;
				_error.RemoveClass( "hidden" );
				return;
			}
			if ( page.State != "ok" || i > 0 && page.Version != _pages[0].Version ) return;
			_pages.Add( page );
			stamp = Math.Max( stamp, page.Stamp );
			count = page.Pages;
		}
		_error.AddClass( "hidden" );
		if ( stamp == _stamp ) return;
		_stamp = stamp;
		_ranks.RemoveClass( "disabled" );
		if ( SameRanks() ) return;
		_shown.Clear();
		_ranks.ClearChoices();
		var wanted = "";
		foreach ( var page in _pages )
			foreach ( var item in page.Items )
			{
				if ( item is not SuperuserMenuRank rank ) continue;
				var title = SuperuserRanksRules.Title( rank );
				_shown.Add( rank.Id );
				_shown.Add( title );
				_ranks.AddWithHint( rank.Id, title, title.ToLowerInvariant() == rank.Id ? "" : rank.Id );
				if ( _last == rank.Id ) wanted = rank.Id;
			}
		_ranks.Set( wanted, true );
	}

	public override void Tick()
	{
		base.Tick();
		if ( _preview ) return;
		if ( _kind == "ui.date" && _entry.Text != _last )
		{
			Check();
			_last = _entry.Text;
		}
		if ( _kind == "ui.keyBind" && _entry.HasFocus != _entry.HasClass( "waiting" ) )
		{
			_entry.SetClass( "waiting", _entry.HasFocus );
			_entry.Text = _entry.HasFocus ? "" : SuperuserMenuKey.Label( _last );
		}
		if ( _version == _data.Version() ) return;
		_version = _data.Version();
		if ( _ranks is not null ) RankList();
		if ( _kind == "ui.playerPicker" && _last != "" ) Check();
	}
}
