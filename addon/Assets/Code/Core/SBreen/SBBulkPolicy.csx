/// <summary>A bulk command computes a plan, never effects. New host actions must opt in here.</summary>
public static class SBBulkPolicy
{
	public const int MaximumTargets = 32;
	public const int Lifetime = 30;

	public static string Prompt( string code ) => "Code: " + code + " · Append to the command within " + Lifetime + "s.";

	public static bool Action( string name )
	{
		switch ( name )
		{
			case "players.kick": case "players.warn": case "players.gag": case "players.ungag":
			case "players.bring": case "players.goto": case "players.teleport": case "players.return": case "players.unstuck":
			case "players.freeze": case "players.unfreeze": case "players.jail": case "players.release":
			case "players.health": case "players.armor": case "players.god": case "players.slay": case "players.respawn":
			case "players.movement": case "players.resetMovement": case "props.clear": case "props.freeze": return true;
		}
		return false;
	}

	public static void Check( SBHandler handler, SBSpec spec, SBToken site )
	{
		var name = spec.Name;
		if ( spec.Context == "pure" || name == "command.reject" || name == "hasPerm" || name == "kv.get"
			|| name == "server.now" || name == "server.uptime" || name.StartsWith( "math." ) || name.StartsWith( "text." )
			|| name.StartsWith( "game." ) || name.StartsWith( "people." ) || name.StartsWith( "metrics." ) ) return;
		if ( !Action( name ) ) throw new Exception( site.At + "Not available during bulk selection: " + name );
		if ( handler.BulkAction != "" && handler.BulkAction != name ) throw new Exception( site.At + "Use one action kind per bulk command." );
		handler.BulkAction = name;
	}
}
