public static class SuperuserSharedStatTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		var item = SuperuserJson.Parse( "{\"key\":\"Roles.Team\",\"label\":\"Team\",\"source\":\"Roles\",\"kind\":\"property\",\"enabled\":false,\"sensitive\":true,\"example\":\"Blue\"}" );
		var team = new SuperuserSharedStat( item );
		if ( !team.Warn || !team.Editable || team.Matches( null, "", true ) ) failures.Add( "Enabling a sensitive stat must warn before sharing it." );
		item["enabled"] = JsonValue.Create( true );
		team = new SuperuserSharedStat( item );
		if ( team.Warn || !team.Editable || !team.Matches( null, "", true ) ) failures.Add( "A shared stat must be immediately revocable." );
		item["kind"] = JsonValue.Create( "integration" );
		team = new SuperuserSharedStat( item );
		if ( !team.Enabled || team.Editable || team.Matches( null, "", true ) || team.Source != SuperuserLocale.Text( "Shared by the game. You can't change it here." ) )
			failures.Add( "An integration's stat was presented as an owner override." );
		item["kind"] = JsonValue.Create( "missing" );
		team = new SuperuserSharedStat( item );
		if ( !team.Editable || !team.Enabled || team.Example != "" || !team.Source.Contains( SuperuserLocale.Text( "Not found in this game" ) ) )
			failures.Add( "A missing game property lost its saved choice or retained a stale example." );
		item["enabled"] = JsonValue.Create( false );
		if ( new SuperuserSharedStat( item ).Editable ) failures.Add( "A missing stat could be newly shared." );

		var component = new string( '財', 61 ) + "財布箱";
		var label = new string( '値', 62 ) + "残高";
		item["key"] = JsonValue.Create( component + "." + label );
		item["source"] = JsonValue.Create( component );
		item["label"] = JsonValue.Create( label );
		item["kind"] = JsonValue.Create( "property" );
		item["example"] = JsonValue.Create( "<b>{0} ₽</b>" );
		var wallet = new SuperuserSharedStat( SuperuserJson.Parse( item.ToJsonString() ) );
		if ( wallet.Label != label || !wallet.Source.Contains( component ) || !wallet.Example.Contains( "<b>{0} ₽</b>" )
			|| !wallet.Matches( new string[] { "財布", "残高" }, "", false ) || wallet.Matches( new string[] { "残高", "absent" }, "", false ) )
			failures.Add( "Long non-Latin stat and source names must remain distinct and searchable, with literal examples." );
		item["label"] = JsonValue.Create( label + "x" );
		if ( !Reject( item ) ) failures.Add( "An oversized stat label could impersonate a shorter one." );
		item["label"] = JsonValue.Create( "Money\u202e" );
		if ( !Reject( item ) ) failures.Add( "A displayed stat could reorder its label with hidden controls." );
		return failures;
	}

	static bool Reject( JsonObject item )
	{
		try { var stat = new SuperuserSharedStat( item ); }
		catch ( Exception ) { return true; }
		return false;
	}
}
