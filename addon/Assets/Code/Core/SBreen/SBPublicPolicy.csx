/// <summary>Only host-owned, per-game, explicit property consent. Script grants are an additional restriction.</summary>
public sealed class SBPublicPolicy
{
	public const int Limit = 32;
	public readonly HashSet<string> Paths = new HashSet<string>();
	public string Game;
	SuperuserDocumentFile _file;

	public static bool Owner( SuperuserRankResolver resolver, string actor ) => actor is not null && actor != SuperuserRankResolver.Console
		&& resolver is not null && !resolver.Testing( actor ) && resolver.MayEditRanks( actor ).IsAllowed;

	public static bool ValidGame( string game )
	{
		if ( string.IsNullOrEmpty( game ) || game.Length > 128 || game.Contains( ".." ) || game[0] == '.' ) return false;
		foreach ( var c in game ) if ( !(c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '.' || c == '_' || c == '-') ) return false;
		return true;
	}

	public static bool Safe( string name )
	{
		if ( !SBMenuField.Allowed( name ) || name == "Flags" ) return false;
		var key = name.ToLowerInvariant().Replace( "_", "" );
		return !key.Contains( "key" ) && !key.Contains( "credential" ) && !key.Contains( "identifier" ) && !key.Contains( "userid" )
			&& !key.Contains( "signature" ) && !key.Contains( "license" ) && !key.Contains( "hash" ) && !key.Contains( "salt" ) && !key.Contains( "addr" )
			&& !key.Contains( "ipv" ) && !key.Contains( "passwd" ) && !key.Contains( "password" ) && !key.Contains( "machine" ) && !key.Contains( "hardware" );
	}

	public static bool Path( string path )
	{
		if ( string.IsNullOrEmpty( path ) || path.Length > 129 ) return false;
		var at = path.IndexOf( '.' );
		return at > 0 && Safe( path.Substring( 0, at ) ) && Safe( path.Substring( at + 1 ) );
	}

	public static string Scalar( string signature )
	{
		var at = signature.IndexOf( ' ' );
		if ( at < 1 ) return null;
		var type = signature.Substring( 0, at );
		if ( type != "String" && type != "Single" && type != "Double" && type != "Int32" && type != "Int16" && type != "Int64"
			&& type != "UInt32" && type != "Byte" && type != "Boolean" ) return null;
		var name = signature.Substring( at + 1 );
		return Safe( name ) ? name : null;
	}

	public void Resolve( List<SBPublicStore> producers, Dictionary<string, string> approved )
	{
		approved.Clear();
		foreach ( var path in Paths )
		{
			var gate = "";
			var claimed = false;
			foreach ( var source in producers )
			{
				if ( !source.Exposed.ContainsKey( path ) ) continue;
				if ( claimed ) { gate = null; break; }
				claimed = true;
				gate = source.Exposed[path];
			}
			if ( gate is not null ) approved[path] = gate;
		}
	}

	public static bool Sensitive( string key )
	{
		var lower = key.ToLowerInvariant();
		return lower.Contains( "team" ) || lower.Contains( "role" ) || lower.Contains( "class" ) || lower.Contains( "job" ) || lower.Contains( "target" );
	}

	public void Open( SuperuserStore store, string game, long now )
	{
		Paths.Clear();
		Game = game;
		_file = null;
		if ( !ValidGame( game ) ) return;
		_file = new SuperuserDocumentFile( "publicstats", 1, SuperuserStoragePaths.Root + "/publicstats/" + game );
		_file.Open( store, now );
		var data = _file.Document?.Data;
		if ( data is null ) return;
		if ( data["game"]?.ToString() != game || data["paths"] is not JsonArray list || list.Count > Limit ) { _file.Refuse( "Invalid sharing settings." ); return; }
		foreach ( var item in list )
		{
			var key = item?.ToString();
			if ( !Path( key ) || !Paths.Add( key ) ) { Paths.Clear(); _file.Refuse( "Invalid sharing settings." ); return; }
		}
	}

	// The audit entry comes first. Without one nothing changes, so no property is ever shared unrecorded.
	public string Change( SuperuserStore store, string path, bool enable, Func<bool> record, Action<string> outcome )
	{
		if ( !record.Invoke() ) return "Could not write to the audit log. Nothing changed.";
		var error = "Could not save shared properties.";
		try { error = Save( store, path, enable ); }
		finally { outcome.Invoke( error ); }
		return error;
	}

	public string Save( SuperuserStore store, string path, bool enable )
	{
		if ( !Path( path ) || _file is null ) return "Invalid sharing request.";
		if ( Paths.Contains( path ) == enable ) return "";
		if ( enable && Paths.Count == Limit ) return "At most 32 shared properties.";
		var data = new JsonObject();
		var list = new JsonArray();
		foreach ( var key in Paths ) if ( key != path ) list.Add( JsonValue.Create( key ) );
		if ( enable ) list.Add( JsonValue.Create( path ) );
		data["game"] = JsonValue.Create( Game );
		data["paths"] = list;
		if ( _file.Save( store, data ) is not null ) return "Could not save shared properties.";
		if ( enable ) Paths.Add( path );
		else Paths.Remove( path );
		return "";
	}
}
