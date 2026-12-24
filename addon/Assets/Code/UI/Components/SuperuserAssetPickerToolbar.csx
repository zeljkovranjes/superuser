/// <summary>The list browser owns the catalog, membership checks and server requests.</summary>
public sealed class SuperuserAssetPickerToolbar : Sandbox.UI.Panel
{
	SuperuserSegmented _tabs;
	List<Sandbox.UI.Label> _cells = new List<Sandbox.UI.Label>();
	List<int> _counts = new List<int>();
	public List<string> TabIds;
	string _sent;
	SuperuserUserPickerField _search;
	SuperuserButton _source;
	SuperuserButton _toggle;
	Sandbox.UI.Panel _manual;
	SuperuserUserPickerField _entry;
	SuperuserButton _submit;
	Sandbox.UI.Label _error;
	string _invalid;
	bool _busy;

	public string Query => _search.Text ?? "";
	public string Mode => _tabs.Value;
	public bool Cloud { get; private set; }
	/// <summary>Return a localized refusal, or an empty string and call SetBusy(false) when the request finishes.</summary>
	public System.Func<string, string> Submit;

	public SuperuserAssetPickerToolbar( string kind, bool custom, JsonObject picker, string addLabel )
	{
		AddClass( "sb-asset-toolbar" );
		var exempt = kind == "exempt";
		var nav = AddChild<Sandbox.UI.Panel>( "ui-nav" );
		_tabs = nav.AddChild<Sandbox.UI.Panel>( "ui-tabs" ).AddChild( new SuperuserSegmented() );
		_tabs.AddClass( "tabs" );
		TabIds = SuperuserMenuHostRows.Texts( picker, "tabs" );
		var titles = SuperuserMenuHostRows.Texts( picker, "labels" );
		if ( TabIds.Count == 0 || TabIds.Count > SBPickerSpec.MaxTabs || TabIds.Count != titles.Count )
		{
			TabIds = new List<string> { "all", "blocked", "allowed" };
			titles = new List<string> { "All", custom ? "In list" : exempt ? "Exempt" : "Blocked", custom ? "Not listed" : exempt ? "Not exempt" : "Allowed" };
		}
		for ( int i = 0; i < TabIds.Count; i++ )
		{
			var title = SuperuserLocale.Text( SBChatText.Clean( titles[i], 24 ) );
			var cell = _tabs.Add( TabIds[i], title, "", title );
			var label = cell.GetChild( 0, false ) as Sandbox.UI.Label;
			label.Tokenize = false;
			_cells.Add( cell.AddChild( new Sandbox.UI.Label( "(0)", "cell-label asset-tab-count" ) ) );
			_counts.Add( 0 );
		}
		_tabs.Set( TabIds[0], false );
		if ( kind == "models" )
		{
			System.Action source = ToggleSource;
			_source = SuperuserFilterChip.Add( nav, "sbox.game", SuperuserLocale.Text( "Search online models instead of installed models." ), source );
		}

		var controls = AddChild<Sandbox.UI.Panel>( "asset-controls" );
		var well = controls.AddChild<Sandbox.UI.Panel>( "superuser-search-field superuser-compact-search" );
		SuperuserIcons.Add( well, "search" );
		_search = well.AddChild( new SuperuserUserPickerField() );
		_search.AddClass( "superuser-search" );
		_search.Placeholder = SearchHint( kind );
		_search.MaxLength = SuperuserSettingDefinition.MaximumBlocklistItemLength;
		System.Action toggle = ToggleManual;
		_toggle = SuperuserFilterChip.Add( controls, SuperuserLocale.Text( custom || kind == "" || SuperuserMenuHostRows.Text( picker, "add" ) != "" ? "Add by ID" : exempt ? "Exempt by ID" : "Block by ID" ), "", toggle );
		_toggle.LeadingIcon( "add" );

		_manual = AddChild<Sandbox.UI.Panel>( "asset-controls hidden" );
		_entry = _manual.AddChild( new SuperuserUserPickerField() );
		_entry.AddClass( "superuser-field" );
		var placeholder = SuperuserMenuHostRows.Text( picker, "placeholder" );
		_entry.Placeholder = placeholder == "" ? EntryHint( kind ) : SBChatText.Clean( placeholder, 128 );
		// Keep overlong pastes detectable instead of submitting a truncated asset path.
		_entry.MaxLength = SuperuserSettingDefinition.MaximumValueLength;
		System.Func<string, bool> key = Key;
		_entry.Keys = key;
		_search.Keys = key;
		System.Action send = Send;
		_submit = _manual.AddChild( new SuperuserButton( addLabel, "secondary", send ) );
		_error = AddChild( new Sandbox.UI.Label( "", "asset-error hidden" ) );
		_error.Tokenize = false;
	}

	public void Counts( SuperuserAssetPickerIndex index )
	{
		for ( int i = 0; i < TabIds.Count; i++ )
		{
			var count = index.Count( i );
			if ( _counts[i] == count ) continue;
			_counts[i] = count;
			_cells[i].Text = "(" + count + ")";
		}
	}

	static string SearchHint( string kind )
	{
		if ( kind == "" ) return SuperuserLocale.Text( "Search items..." );
		if ( kind == "models" ) return SuperuserLocale.Text( "Search by name or model path..." );
		if ( kind == "tools" || kind == "exempt" ) return SuperuserLocale.Text( "Search by tool name or ID..." );
		if ( kind == "inputs" ) return SuperuserLocale.Text( "Search by device or input name..." );
		return SuperuserLocale.Text( "Search by name or prefab path..." );
	}

	static string EntryHint( string kind )
	{
		if ( kind == "" ) return SuperuserLocale.Text( "Enter an ID..." );
		if ( kind == "models" ) return SuperuserLocale.Text( "Enter a model path or package ID..." );
		if ( kind == "tools" || kind == "exempt" ) return SuperuserLocale.Text( "Enter a tool ID (e.g. remover)..." );
		if ( kind == "inputs" ) return SuperuserLocale.Text( "Enter a device input ID (e.g. MotorEntity.Toggle)..." );
		if ( kind == "entities" ) return SuperuserLocale.Text( "Enter an entity ID or prefab path..." );
		return SuperuserLocale.Text( "Enter asset ID or prefab path (e.g. /weapons/camera/camera.prefab)..." );
	}

	public void FocusSearch() => _search.Focus();

	public void AllowManual( bool allow )
	{
		_toggle.SetClass( "hidden", !allow );
		_toggle.SetEnabled( allow, "" );
		if ( !allow && !_manual.HasClass( "hidden" ) ) ToggleManual();
	}

	void ToggleSource()
	{
		Cloud = !Cloud;
		SuperuserFilterChip.SetActive( _source, Cloud );
		_search.Placeholder = Cloud ? SuperuserLocale.Text( "Search models on sbox.game..." ) : SearchHint( "models" );
		FocusSearch();
	}

	void ToggleManual()
	{
		var show = _manual.HasClass( "hidden" );
		_manual.SetClass( "hidden", !show );
		SuperuserFilterChip.SetActive( _toggle, show );
		if ( show ) _entry.Focus();
		else
		{
			ClearError();
			FocusSearch();
		}
	}

	bool Key( string key )
	{
		if ( key == "escape" && !_manual.HasClass( "hidden" ) )
		{
			SuperuserEscape.Take();
			ToggleManual();
			return true;
		}
		if ( !_entry.HasFocus || (key != "enter" && key != "pad_enter") ) return false;
		_submit.Press();
		return true;
	}

	public void SetBusy( bool busy )
	{
		if ( _busy == busy ) return;
		_busy = busy;
		_submit.SetEnabled( !busy, "" );
	}

	void Send()
	{
		if ( _manual.HasClass( "hidden" ) ) return;
		var value = (_entry.Text ?? "").Trim();
		string error;
		if ( value == "" ) error = SuperuserLocale.Text( "Enter an ID or path." );
		else if ( value.Contains( ',' ) || value.Contains( ';' ) || value.Contains( '\n' ) || value.Contains( '\r' ) )
			error = SuperuserLocale.Text( "Enter one item at a time." );
		else if ( value.Length > SuperuserSettingDefinition.MaximumBlocklistItemLength ) error = SuperuserLocale.Text( "This entry is too long." );
		else error = Submit( value );

		if ( error != "" ) ShowError( error );
		else
		{
			ClearError();
			if ( _busy ) _sent = _entry.Text;
			else _entry.Text = "";
		}
		_entry.Focus();
	}

	public void Answer( SuperuserMenuResult result )
	{
		if ( _sent is null ) return;
		if ( _entry.Text == _sent )
		{
			if ( result is not null && result.State == "ok" ) _entry.Text = "";
			else ShowError( result is null ? "Could not save this ID." : result.Text );
		}
		_sent = null;
	}

	public void ShowError( string error )
	{
		_invalid = _entry.Text ?? "";
		if ( !_manual.HasClass( "hidden" ) ) _entry.AddClass( "invalid" );
		_error.Text = SBChatText.Clean( error, 256 );
		_error.RemoveClass( "hidden" );
	}

	public void ClearError()
	{
		_invalid = null;
		_error.Text = "";
		_entry.RemoveClass( "invalid" );
		_error.AddClass( "hidden" );
	}

	public override void Tick()
	{
		base.Tick();
		if ( _invalid is not null && (_entry.Text ?? "") != _invalid ) ClearError();
	}
}
