/// <summary>Shared sizing and sorting for header and row. Only the validated field key becomes a class.</summary>
public sealed class SBRosterColumn
{
	public string Key;
	string _caption;
	Sandbox.UI.Label _arrow;

	public SBRosterColumn( string spec )
	{
		var colon = spec.IndexOf( ':' );
		Key = colon < 0 ? spec : spec.Substring( 0, colon );
		if ( colon >= 0 ) _caption = spec.Substring( colon + 1 );
		else if ( Key == "name" ) _caption = SuperuserLocale.Text( "Players" );
		else if ( Key == "steamid" ) _caption = SuperuserLocale.Text( "Steam ID" );
		else if ( Key == "ratio" ) _caption = "K/D";
		else if ( Key == "avatar" || Key == "mute" || Key == "actions" ) _caption = "";
		else _caption = SuperuserLocale.Text( Key.Substring( 0, 1 ).ToUpperInvariant() + Key.Substring( 1 ) );
	}

	public Sandbox.UI.Panel Cell( Sandbox.UI.Panel parent )
	{
		return parent.AddChild<Sandbox.UI.Panel>( "sb-score-cell sb-score-" + Key );
	}

	public void Header( Sandbox.UI.Panel parent, SBScoreboard board )
	{
		var cell = Cell( parent );
		if ( _caption != "" ) SBScoreboard.Literal( cell, "sb-score-caption", _caption );
		if ( Key == "avatar" || Key == "mute" || Key == "actions" ) return;
		_arrow = SuperuserIcons.Add( cell, "chevron-down" );
		cell.AddClass( "sortable" );
		System.Action sort = () => board.SortBy( Key );
		cell.AddEventListener( "onclick", sort );
	}

	public void Indicate( bool selected, bool descending, Color ink )
	{
		if ( _arrow is null ) return;
		_arrow.SetClass( "hidden", !selected );
		if ( !selected ) return;
		_arrow.Style.FontColor = ink;
		SuperuserIcons.Set( _arrow, descending ? "chevron-down" : "chevron-up" );
	}
}
