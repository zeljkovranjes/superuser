/// <summary>Preview exactly the provider's scaling and rounding. Changing any input invalidates the reviewed batch.</summary>
public sealed class SBStatBulk : Sandbox.UI.Panel
{
	const int PageSize = 10;
	SBStatWorkspace _owner;
	SuperuserDropdown _category;
	SuperuserDropdown _field;
	SuperuserTextField _percent;
	SuperuserButton _apply;
	SuperuserButton _preview;
	Sandbox.UI.Label _summary;
	Sandbox.UI.Panel _rows;
	SuperuserPager _pager;
	List<SBStatItem> _items = new List<SBStatItem>();
	List<SBStatField> _fields = new List<SBStatField>();
	List<string> _results = new List<string>();
	string _reviewed;
	string _amount;

	public SBStatBulk( SBStatWorkspace owner, SuperuserModal modal )
	{
		_owner = owner;
		StyleSheet.Load( SBStatWorkspace.Sheet );
		AddClass( "stat-dialog" );
		var config = owner.Config;
		_category = AddChild( new SuperuserPropertyRow( SuperuserLocale.Text( "Category" ), "choice" ) ).AddDropdown();
		SBStatBrowser.Categories( _category, owner.Snapshot.Items, owner.Selected.Category );
		_field = AddChild( new SuperuserPropertyRow( SuperuserLocale.Text( "Stat" ), "choice" ) ).AddDropdown();
		foreach ( var label in config.Bulk.Keys )
		{
			_field.Add( config.Bulk[label], label );
			if ( _field.Value == "" ) _field.Set( config.Bulk[label], false );
		}
		var row = AddChild( new SuperuserPropertyRow( SuperuserLocale.Text( "Change (%)" ), "number" ) );
		_percent = SuperuserSearchInput.Plain( row, SuperuserArgumentParser.Format( config.MinPercent ) + " … +" + SuperuserArgumentParser.Format( config.MaxPercent ), "", 24 );
		foreach ( var control in Children ) control.GetChild( 0, false ).Tooltip = "";
		System.Action<string> invalidate = value => InvalidatePreview();
		_field.Changed = invalidate;
		_category.Changed = invalidate;
		_summary = SBRegistryRow.Plain( this, "stat-feedback", "" );
		_rows = AddChild<Sandbox.UI.Panel>( "stat-preview" );
		_pager = AddChild( new SuperuserPager() );
		System.Action<int> show = ShowPage;
		_pager.Changed = show;
		System.Action preview = Preview;
		_preview = modal.AddAction( SuperuserLocale.Text( "Preview" ), "secondary", preview );
		System.Action apply = Apply;
		_apply = modal.AddAction( SuperuserLocale.Text( "Apply" ), "primary", apply );
		InvalidatePreview();
	}

	void InvalidatePreview()
	{
		_reviewed = null;
		_amount = _percent.Text ?? "";
		_items.Clear();
		_fields.Clear();
		_results.Clear();
		ShowPage( 0 );
		var n = Percent();
		var valid = double.IsFinite( n ) && n != 0 && n >= _owner.Config.MinPercent && n <= _owner.Config.MaxPercent;
		_percent.SetClass( "invalid", !valid && _amount != "" );
		_summary.SetClass( "error", !valid && _amount != "" );
		_summary.Text = SuperuserLocale.Text( valid ? "Preview the changes before applying." : "Enter a nonzero percentage within the range." );
		_preview.SetEnabled( valid, "" );
		_apply.SetEnabled( false, "" );
	}

	double Percent()
	{
		var text = _amount.Trim().Replace( ",", "." ).Replace( "−", "-" );
		if ( text.EndsWith( "%" ) ) text = text.Substring( 0, text.Length - 1 ).Trim();
		if ( !SuperuserArgumentParser.IsNumber( text ) ) return double.NaN;
		var encoded = SuperuserArgumentParser.Format( SuperuserArgumentParser.ReadNumber( text ) );
		return SuperuserArgumentParser.ReadNumber( encoded );
	}

	void Preview()
	{
		InvalidatePreview();
		if ( _preview.HasClass( "disabled" ) ) return;
		var percent = Percent();
		var keys = _field.Value.Split( ',' );
		int failures = 0;
		foreach ( var item in _owner.Snapshot.Items )
		{
			if ( _category.Value != "" && item.Category != _category.Value ) continue;
			foreach ( var field in item.Fields )
			{
				if ( field.Kind != "number" && field.Kind != "integer" || !keys.Contains( field.Key ) ) continue;
				var value = _owner.Saved( item, field );
				var next = field.Scale( percent, value );
				if ( next == value ) continue;
				if ( next is null ) failures++;
				_items.Add( item );
				_fields.Add( field );
				_results.Add( next );
			}
		}
		ShowPage( 0 );
		_summary.SetClass( "error", failures != 0 );
		_summary.Text = failures != 0 ? SuperuserLocale.Text( "Out of range" ) + ": " + failures :
			_results.Count == 0 ? SuperuserLocale.Text( "No values would change." ) : SuperuserLocale.Text( "Changes" ) + ": " + _results.Count;
		if ( failures != 0 || _results.Count == 0 ) return;
		_reviewed = SuperuserArgumentParser.Format( percent );
		_apply.SetEnabled( true, "" );
	}

	void ShowPage( int page )
	{
		_rows.DeleteChildren( true );
		_pager.Set( page, (_results.Count + PageSize - 1) / PageSize );
		for ( int i = page * PageSize; i < _results.Count && i < (page + 1) * PageSize; i++ )
		{
			var item = _items[i];
			var field = _fields[i];
			var result = _results[i];
			var line = _rows.AddChild<Sandbox.UI.Panel>( "ui-action-row stat-change" );
			var caption = line.AddChild<Sandbox.UI.Panel>( "stat-caption" );
			SuperuserText.Clip( SBRegistryRow.Plain( caption, "stat-name", item.Name + " · " + field.Label ) );
			SuperuserText.Clip( SBRegistryRow.Plain( caption, "stat-id", item.Id ) );
			var text = _owner.Saved( item, field ) + " → " + (result ?? SuperuserLocale.Text( "Out of range" ));
			SBRegistryRow.Plain( line, "stat-result", text ).SetClass( "error", result is null );
		}
	}

	void Apply()
	{
		if ( _reviewed is null || _amount != _percent.Text ) { InvalidatePreview(); return; }
		var batch = new Dictionary<string, string>();
		batch["key"] = _field.Value;
		batch["percent"] = _reviewed;
		_owner.Submit( "bulk", _category.Value, SBStatWire.Patch( batch ) );
	}

	public override void Tick()
	{
		base.Tick();
		if ( _amount != _percent.Text ) InvalidatePreview();
	}
}
