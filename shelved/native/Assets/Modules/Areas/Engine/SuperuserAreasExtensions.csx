/// <summary>Finds the game support (<see cref="SuperuserAreaGame"/>) and teams (<see cref="SuperuserAreaTeams"/>) among the loaded scripts.</summary>
public static class SuperuserAreasExtensions
{
	const int MostTypes = 64;

	/// <summary>The game's support for area rules, or null when there is none for this game.</summary>
	public static SuperuserAreaGame FindGame()
	{
		var seen = 0;
		foreach ( var type in TypeLibrary.GetTypes<SuperuserAreaGame>() )
		{
			if ( ++seen > MostTypes ) break;
			var name = type.ToString();
			if ( name == "SuperuserAreaGame" ) continue;
			try
			{
				var game = TypeLibrary.Create<SuperuserAreaGame>( name );
				if ( game is not null ) return game;
			}
			catch ( Exception e ) { Log.Warning( "Areas: the game support " + name + " couldn't be made: " + e.Message ); }
		}
		return null;
	}

	/// <summary>The game's teams, or null when no game or addon offers any.</summary>
	public static SuperuserAreaTeams FindTeams()
	{
		var seen = 0;
		foreach ( var type in TypeLibrary.GetTypes<SuperuserAreaTeams>() )
		{
			if ( ++seen > MostTypes ) break;
			var name = type.ToString();
			if ( name == "SuperuserAreaTeams" ) continue;
			try
			{
				var teams = TypeLibrary.Create<SuperuserAreaTeams>( name );
				if ( teams is not null ) return teams;
			}
			catch ( Exception e ) { Log.Warning( "Areas: the teams of " + name + " couldn't be made: " + e.Message ); }
		}
		return null;
	}
}
