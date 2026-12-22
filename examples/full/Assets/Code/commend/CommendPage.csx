/// <summary>The sidebar page: the most commended players.</summary>
public sealed class CommendPage : SuperuserPanel
{
	Sandbox.UI.Panel _list;

	public override void Build()
	{
		var bar = Row( this );
		Text( bar, "The 20 players others thanked most." );
		Button( bar, "Refresh", "secondary", Refresh );
		_list = Column( Card( this, "Most commended" ) );
		Refresh();
	}

	void Refresh() => Ask( "top", "", Show );

	void Show( bool ok, string answer )
	{
		_list.DeleteChildren( true );
		if ( !ok )
		{
			Empty( _list, answer );
			return;
		}
		var rows = JsonNode.Parse( answer ) as JsonArray;
		if ( rows.Count == 0 ) Empty( _list, "Nobody was commended yet." );
		foreach ( var row in rows ) Stat( _list, row["name"].GetValue<string>(), row["count"].GetValue<int>().ToString() );
	}
}
