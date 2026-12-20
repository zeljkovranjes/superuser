/// <summary>Stages the scalar controls above this action in one declaration scope. Saves still use the host's authorized setting path.</summary>
public sealed class SBSettingsSubmit : Sandbox.UI.Panel
{
	List<SuperuserMenuSettingRow> _rows = new List<SuperuserMenuSettingRow>();
	List<SBContent> _previews = new List<SBContent>();
	SuperuserButton _save;

	public SBSettingsSubmit( string label )
	{
		AddClass( "sb-settings-submit" );
		System.Action submit = Submit;
		_save = AddChild( new SuperuserButton( label, "secondary", submit ) );
	}

	public void Bind()
	{
		System.Action update = Refresh;
		foreach ( var element in Parent.Descendants )
		{
			if ( element is not SuperuserMenuSettingRow row || !row.Stage( update ) ) continue;
			_rows.Add( row );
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
		foreach ( var row in _rows ) if ( row.PendingEdit ) row.CommitDraft();
		Refresh();
	}
}
