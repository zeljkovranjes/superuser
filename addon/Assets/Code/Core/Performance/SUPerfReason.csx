/// <summary>Only frame measurements can explain a spike. A nearby scene survey is separate context.</summary>
public static class SUPerfReason
{
	// A majority of the work and a clear majority of the increase must agree.
	public static string Dominant( double physics, double script, double game, double usualPhysics, double usualScript, double usualGame )
	{
		var total = physics + script + game;
		var p = Math.Max( 0, physics - usualPhysics );
		var s = Math.Max( 0, script - usualScript );
		var g = Math.Max( 0, game - usualGame );
		var floor = Math.Max( 0.5, (p + s + g) * 0.6 );
		if ( p > floor && physics > total * 0.5 ) return "physics";
		if ( s > floor && script > total * 0.5 ) return "script";
		if ( g > floor && game > total * 0.5 ) return "game";
		return "";
	}

	public static bool LikelyPile( string part, int largest, int awake, bool partial, double scanOffset ) =>
		part == "physics" && !partial && Math.Abs( scanOffset ) <= 3 && largest >= 2 && largest * 3 >= awake * 2;

	public static string Describe( JsonNode spike )
	{
		var total = Math.Round( spike["ms"].GetValue<double>() ).ToString();
		var part = spike["part"].ToString();
		if ( part == "outside" ) return SuperuserLocale.Format( "{0} ms passed between two frames: network messages, engine work or waiting, not your game code.", total, null, null );
		if ( part == "physics" ) return SuperuserLocale.Format( "Mostly physics: {0} of {1} ms", Math.Round( spike["physicsMs"].GetValue<double>() ).ToString(), total, null );
		if ( part == "game" ) return SuperuserLocale.Format( "Mostly game code: {0} of {1} ms. s&box doesn't let addons see which component.", Math.Round( spike["gameMs"].GetValue<double>() ).ToString(), total, null );
		if ( part == "script" )
		{
			var scripts = spike["modules"] as JsonArray;
			var ms = spike["scriptMs"].GetValue<double>();
			if ( scripts.Count > 0 && scripts[0]["ms"].GetValue<double>() > ms * 0.6 )
				return SuperuserLocale.Format( "Mostly module {0}: {1} of {2} ms", scripts[0]["name"].ToString(), Math.Round( scripts[0]["ms"].GetValue<double>() ).ToString(), total );
			return SuperuserLocale.Format( "Mostly modules: {0} of {1} ms", Math.Round( ms ).ToString(), total, null );
		}
		return SuperuserLocale.Text( "No clear cause" );
	}

	public static string Context( JsonNode spike )
	{
		if ( spike["likelyPile"] is null ) return "";
		return SuperuserLocale.Format( "Likely pile at {0}", spike["likelyPile"].ToString(), null, null ) +
			(spike["likelyOwner"] is null ? "" : " (" + spike["likelyOwner"] + ")");
	}

	public static string Change( JsonNode spike )
	{
		if ( spike["change"] is null ) return "";
		var delta = spike["change"].GetValue<int>();
		if ( delta == 0 ) return SuperuserLocale.Text( "Object count unchanged" );
		return SuperuserLocale.Format( delta > 0 ? "{0} more objects since the last scan" : "{0} fewer objects since the last scan", Math.Abs( delta ).ToString(), null, null );
	}
}
