/// <summary>Stages the scalar controls above this action in one declaration scope. Saves still use the host's authorized setting path.</summary>
public sealed class SBSettingsSubmit : Sandbox.UI.Panel
{
	List<SuperuserMenuSettingRow> _rows = new List<SuperuserMenuSettingRow>();
	List<SBContent> _previews = new List<SBContent>();
	SuperuserButton _save;
	SBPage _page;

	public SBSettingsSubmit( SBPage page, string label )
	{
		_page = page;
		AddClass( "sb-settings-submit" );
		System.Action submit = Submit;
		_save = AddChild( new SuperuserButton( label, "secondary", submit ) );
	}

	public void Bind()
	{
		for ( int i = _rows.Count - 1; i >= 0; i-- )
			if ( !_rows[i].IsValid() || _rows[i].IsDeleting ) _rows.RemoveAt( i );
		_previews.Clear();
		System.Action update = Refresh;
		foreach ( var section in Parent.Children )
		{
			if ( section == this ) break;
			foreach ( var element in section.Descendants )
				if ( element is SuperuserMenuSettingRow row && row.Stage( update ) ) _rows.Add( row );
		}
		foreach ( var element in Parent.Descendants )
			if ( element is SBContent part && part.Watch( _rows ) ) _previews.Add( part );
		SetClass( "hidden", _rows.Count == 0 );
		Refresh();
	}

	void Refresh()
	{
		foreach ( var part in _previews ) part.Schedule();
		foreach ( var row in _rows )
		{
			if ( !row.PendingEdit ) continue;
			_save.SetEnabled( true, "" );
			return;
		}
		_save.SetEnabled( false, "" );
	}

	void Submit()
	{
		_page.RefreshSettings();
		foreach ( var row in _rows ) if ( row.PendingEdit ) row.CommitDraft();
		Refresh();
	}
}
