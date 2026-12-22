/// <summary>The card on Home: the player commended most.</summary>
public sealed class CommendCard : SuperuserPanel
{
	public override void Build() => Ask( "top", "", Show );

	void Show( bool ok, string answer )
	{
		var rows = ok ? JsonNode.Parse( answer ) as JsonArray : new JsonArray();
		if ( rows.Count == 0 ) Empty( this, "Nobody was commended yet." );
		else Stat( this, rows[0]["name"].GetValue<string>(), rows[0]["count"].GetValue<int>().ToString() );
	}
}
