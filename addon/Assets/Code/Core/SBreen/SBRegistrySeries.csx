public sealed class SBRegistrySeries
{
	public int Visitors;
	public int Subscribers;
	public int UniqueSubscribers;
	public int Favorites;
	public int UniqueFavorites;
	public int Up;
	public int Down;
	public List<string> Dates = new List<string>();
	public List<int> Cumulative = new List<int>();
	public List<int> Visits = new List<int>();
	public List<int> Ratings = new List<int>();
	public List<int> Positive = new List<int>();
	public List<int> New = new List<int>();
 	public List<int> Retained = new List<int>();

	static int Read( JsonObject row, string key )
	{
		var value = row[key].GetValue<int>();
		if ( value < 0 || value > 1000000000 ) throw new Exception( "Invalid audience count." );
		return value;
	}

	public SBRegistrySeries( JsonObject item )
	{
		Visitors = Read( item, "visitors" );
		Subscribers = Read( item, "subscribers" );
		UniqueSubscribers = Read( item, "uniqueSubscribers" );
		Favorites = Read( item, "favorites" );
		UniqueFavorites = Read( item, "uniqueFavorites" );
		Up = Read( item, "up" );
		Down = Read( item, "down" );
		if ( Favorites > UniqueFavorites || Subscribers > UniqueSubscribers ) throw new Exception( "Invalid lifetime totals." );
		var days = SuperuserJson.Array( item, "days", 90, "analytics" );
		for ( int i = 0; i < days.Count; i++ )
		{
			var day = SuperuserJson.Item( days, i, "analytics" );
			var date = SuperuserJson.Text( day, "date", 10, "analytics" );
			if ( !SuperuserBackups.IsDay( date ) || i > 0 && string.CompareOrdinal( date, Dates[i - 1] ) <= 0 ) throw new Exception( "Invalid reporting date." );
			Dates.Add( date );
			Visits.Add( Read( day, "visitors" ) );
			Ratings.Add( Read( day, "ratings" ) );
			Positive.Add( Read( day, "positive" ) );
			New.Add( Read( day, "subscribers" ) );
			Cumulative.Add( Read( day, "cumulative" ) );
 			if ( day.ContainsKey( "retained" ) )
 			{
 				var retained = Read( day, "retained" );
 				if ( retained > New[i] ) throw new Exception( "Invalid retained subscriber count." );
 				Retained.Add( retained );
 			}
			if ( Positive[i] > Ratings[i] || i > 0 && Cumulative[i] - Cumulative[i - 1] != New[i] ) throw new Exception( "Inconsistent daily statistics." );
		}
 		if ( Retained.Count != 0 && Retained.Count != New.Count ) throw new Exception( "Incomplete retention data." );
	}

	public string Percentage( bool positive )
	{
		if ( Up + Down == 0 ) return "0%";
		var percent = (int)Math.Round( 100.0 * Up / (Up + Down) );
		return (positive ? percent : 100 - percent) + "%";
	}
}
