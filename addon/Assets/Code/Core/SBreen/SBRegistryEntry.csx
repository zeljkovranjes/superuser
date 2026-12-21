/// <summary>Public metadata. The author and verification badge come from the registry account, not source declarations.</summary>
public sealed class SBRegistryEntry
{
	public string Id;
	public string Version;
	public string MinSuperuser;
	public string Hash;
	public string Title;
	public string Author;
	public string Publisher;
	public string Description;
	public string Changelog;
	public int Up;
	public int Down;
	public int Stars;
	public int Vote;
	public bool Favorite;
 	public int Favorites;
 	public int Reviews;
 	public long Published;
 	public bool Analytics;
	public bool Subscribed;
	public int Subscribers;
	public bool Mine;
	public string Category;
	public bool Verified;
	public List<string> Capabilities;

	public SBRegistryEntry( JsonObject item )
	{
		Id = SuperuserJson.Text( item, "id", 96, "module" );
		Version = SuperuserJson.Text( item, "version", 64, "module" );
		MinSuperuser = SuperuserJson.Text( item, "minSuperuser", 64, "module" );
		if ( !SBRegistryWire.Version( MinSuperuser ) ) throw new Exception( "Invalid Superuser version requirement." );
		Hash = SuperuserJson.Text( item, "hash", 64, "module" );
		Title = SuperuserJson.Text( item, "title", 256, "module" );
		Author = SuperuserJson.Text( item, "author", 256, "module" );
		Publisher = item.ContainsKey( "publisher" ) ? SuperuserJson.Text( item, "publisher", 33, "module" ) : "";
		if ( Publisher != "" && !ValidPublisher( Publisher ) ) throw new Exception( "Invalid registry publisher." );
		Description = SuperuserJson.Text( item, "description", 4096, "module" );
		Changelog = item.ContainsKey( "changelog" ) ? SuperuserJson.Text( item, "changelog", 1024, "module" ) : "";
 		if ( item.ContainsKey( "published" ) ) Published = SBRegistryWire.Timestamp( item, "published" );
		if ( item.ContainsKey( "up" ) || item.ContainsKey( "down" ) || item.ContainsKey( "stars" ) || item.ContainsKey( "vote" ) || item.ContainsKey( "favorite" ) )
			UpdateRating( item );
		if ( item.ContainsKey( "subscribed" ) || item.ContainsKey( "subscribers" ) || item.ContainsKey( "mine" ) )
			UpdateSubscription( item );
		Category = SuperuserJson.Text( item, "category", 16, "module" );
		Verified = item["verified"].GetValue<bool>();
		Capabilities = SuperuserJson.Texts( item, "capabilities", 256, 176, "module" );
		if ( !SuperuserKey.IsValid( Id ) || !SBRegistryWire.Digest( Hash ) || !SBRegistryWire.Version( Version ) || !SBRegistryWire.Category( Category ) )
			throw new Exception( "Invalid module metadata." );
	}

	public static bool ValidPublisher( string value )
	{
		if ( value is null || value.Length != 33 || value[0] != 'p' ) return false;
		for ( var i = 1; i < value.Length; i++ )
		{
			var c = value[i];
			if ( !(c >= '0' && c <= '9') && !(c >= 'a' && c <= 'f') ) return false;
		}
		return true;
	}

	public static void CheckRating( JsonObject item ) => ReadRating( item, null );

	public void UpdateRating( JsonObject item ) => ReadRating( item, this );

	static void ReadRating( JsonObject item, SBRegistryEntry target )
	{
		var up = item["up"].GetValue<int>();
		var down = item["down"].GetValue<int>();
		var stars = item["stars"].GetValue<int>();
		var vote = item["vote"].GetValue<int>();
		var favorite = item["favorite"].GetValue<bool>();
 		var favorites = item.ContainsKey( "favorites" ) ? item["favorites"].GetValue<int>() : -1;
 		var reviews = item.ContainsKey( "reviews" ) ? item["reviews"].GetValue<int>() : -1;
 		if ( item.ContainsKey( "favorites" ) && (favorites < 0 || favorite && favorites == 0) || item.ContainsKey( "reviews" ) && reviews < 0 )
 			throw new Exception( "Invalid registry totals." );
		if ( up < 0 || down < 0 || stars < 0 || stars > 5 || (stars == 0) != ((long)up + down < 25)
			|| vote < -1 || vote > 1 || vote == 1 && up == 0 || vote == -1 && down == 0 )
			throw new Exception( "Invalid registry rating." );
		if ( target is null ) return;
		target.Up = up;
		target.Down = down;
		target.Stars = stars;
		target.Vote = vote;
		target.Favorite = favorite;
 		if ( favorites >= 0 ) target.Favorites = favorites;
 		if ( reviews >= 0 ) target.Reviews = reviews;
	}

	public static void CheckSubscription( JsonObject item ) => ReadSubscription( item, null );

	public void UpdateSubscription( JsonObject item ) => ReadSubscription( item, this );

	static void ReadSubscription( JsonObject item, SBRegistryEntry target )
	{
		var subscribed = item["subscribed"].GetValue<bool>();
		var subscribers = item["subscribers"].GetValue<int>();
		var mine = item["mine"].GetValue<bool>();
 		var analytics = item.ContainsKey( "analytics" ) ? item["analytics"].GetValue<bool>() : mine;
		if ( subscribers < 0 || subscribed && subscribers == 0 ) throw new Exception( "Invalid registry subscription." );
		if ( target is null ) return;
		target.Subscribed = subscribed;
		target.Subscribers = subscribers;
		target.Mine = mine;
 		target.Analytics = analytics;
	}

	public string CategoryName() => Category == "ui" ? "UI" : char.ToUpperInvariant( Category[0] ) + Category.Substring( 1 );

	public static string Tone( string capability )
	{
		if ( capability == "commands.bulk" || capability.StartsWith( "bans." ) || capability == "props.clear" || capability == "maps.change" || capability == "players.slay"
			|| capability == "ownership.remove" || capability == "ownership.removeModel" || capability == "ownership.removeCategory" ) return "heavy";
		if ( capability == "contact.remove" || capability == "contact.kill" || capability == "contact.free" ) return "heavy";
		if ( capability == "ui.web_view" || capability.StartsWith( "http." ) || capability.StartsWith( "domain:" ) ) return "moderation";
		if ( capability == "ui.statEditor" || capability.StartsWith( "stats." ) && SBCatalog.Find( capability )?.Result == "void" ) return "heavy";
		if ( capability == "ui.collection" || capability.StartsWith( "records." ) || capability.StartsWith( "contact." ) ) return "moderation";
		if ( capability == "ownership.freeze" || capability == "rule.deny" || capability == "permission.declare" ) return "moderation";
 		if ( capability.StartsWith( "storage." ) || capability.StartsWith( "network." ) || capability.StartsWith( "entities." )
 			|| capability.StartsWith( "kv." ) || capability.StartsWith( "hooks." ) || capability.StartsWith( "logs." ) ) return "moderation";
		if ( capability == "players.read" || capability == "players.list" || capability == "player.read" ) return "";
		if ( capability.StartsWith( "players." ) || capability == "ui.webview" || capability == "event.cancel" || capability == "chat.broadcast" || capability == "chat.cancel" ) return "moderation";
		return "";
	}
}
