/// <summary>One registry exchange. Only validated URL-safe fields enter the link; the key never enters this object.</summary>
public sealed class SBRegistryWire
{
	public const int PageSize = 20;
	public const int MaxPage = 100;
 	public const int ReviewPageSize = 8;
 	public const int ReviewLimit = 768;
	public const int MaxSource = SBCompiler.MaximumBytes;
	const int PieceSize = 6000;
	public string Operation { get; private set; }
	public string Query { get; private set; }
	public string Id { get; private set; }
	public string Pin { get; private set; }
	public string Source { get; private set; }
	public int Page { get; private set; }
	string _encoded;
	string _author;
	string _viewer;
	string _codec;
	string _manifest;
	string _moderation;
 	string _filter;
 	string _reviewKey;
 	bool _enabled;
 	int _vote;
	SuperuserRemoteText _text;
	int _piece;
	int _pieces;
	List<string> _files;
	List<int> _starts;

	public static bool Category( string value ) => value == "moderation" || value == "gameplay" || value == "utility" || value == "ui";

 	public static bool Digest( string value ) => Hex( value, 64 );
 
 	static bool Hex( string value, int length )
 	{
 		if ( value is null || value.Length != length ) return false;
		for ( var i = 0; i < value.Length; i++ )
		{
			var c = value[i];
			if ( !(c >= '0' && c <= '9') && !(c >= 'a' && c <= 'f') ) return false;
		}
		return true;
	}

 	public static long Timestamp( JsonObject item, string name )
 	{
 		var ms = SuperuserJson.Long( item, name, "registry" );
 		if ( ms < 0 || ms / 1000 > SuperuserUtc.MaximumSeconds ) throw new Exception( "Invalid registry date." );
 		return ms;
 	}
 
	// No lexical version comparisons (1.10 > 1.9) or integer overflow. Unknown local versions cannot be overwritten.
	public static bool Version( string value )
	{
		if ( string.IsNullOrEmpty( value ) || value.Length > 20 ) return false;
		var parts = value.Split( '.' );
		if ( parts.Length != 3 ) return false;
		foreach ( var part in parts )
		{
			if ( part == "" || part.Length > 6 || part.Length > 1 && part[0] == '0' ) return false;
			foreach ( var c in part ) if ( c < '0' || c > '9' ) return false;
		}
		return true;
	}

	public static bool Newer( string candidate, string installed )
	{
		if ( !Version( candidate ) || !Version( installed ) ) return false;
		var next = candidate.Split( '.' );
		var old = installed.Split( '.' );
		for ( var i = 0; i < 3; i++ )
		{
			if ( next[i].Length != old[i].Length ) return next[i].Length > old[i].Length;
			if ( next[i] != old[i] ) return string.CompareOrdinal( next[i], old[i] ) > 0;
		}
		return false;
	}

	public static string Hash( SuperuserRemoteText text, string source )
	{
		return text.Hex( new SuperuserRemoteHash().Sha256( text.Utf8( source ) ) );
	}

	public static bool Identified( string viewer ) => SuperuserSteamId.IsValid( viewer ) && viewer.Length == 17;

	public static string Unavailable( int seconds, bool steam )
	{
		var reply = new JsonObject();
		reply["ok"] = JsonValue.Create( false );
		reply["retryAfter"] = JsonValue.Create( Math.Clamp( seconds, 1, 60 ) );
		reply["error"] = JsonValue.Create( steam ? "Steam sign-in is unavailable. Installed modules keep running." : "The registry is temporarily unavailable. Installed modules keep running." );
		return reply.ToJsonString();
	}

	// Presentation policy only. The registry checks the signed caller against the
	// current role, account ownership and release before committing a change.
	public static bool CanModerate( string action, string role, bool own, bool canApprove )
	{
		var admin = role == "admin";
		var staff = admin || role == "moderator";
		if ( action == "withdraw" ) return own;
		if ( action == "dependents" ) return staff || own;
		if ( action == "submissions" || action == "submissionSource" || action == "approve" || action == "reject" ) return admin && canApprove;
		if ( action == "verify" || action == "unverify" || action == "security" || action == "purge" || action == "reverse" || action == "role" || action == "staff" ) return admin;
		return staff || action == "report";
	}

	public static bool NeedsPreview( string action ) => action == "withdraw" || action == "security" || action == "purge" || action == "delete" || action == "unlist";

	void Moderation( JsonObject input )
	{
		_moderation = SuperuserJson.Text( input, "action", 24, "registry" );
		var security = _moderation == "security" || _moderation == "purge";
		if ( security )
		{
			if ( input["security"] is null || !input["security"].GetValue<bool>() || string.IsNullOrWhiteSpace( SuperuserJson.Text( input, "reason", 256, "registry" ) ) )
				throw new Exception( "Permanent removal requires an explicit security decision and reason." );
		}
		else if ( input.ContainsKey( "security" ) ) throw new Exception( "Unexpected security flag." );
		var pinned = _moderation == "withdraw" || _moderation == "security";
		if ( pinned || _moderation == "dependents" && input.ContainsKey( "hash" ) )
		{
			Id = SuperuserJson.Text( input, "target", 48, "registry" );
			Pin = SuperuserJson.Text( input, "hash", 64, "registry" );
			if ( !SBCompiler.LegalId( Id ) || !Digest( Pin ) || input.ContainsKey( "ids" ) ) throw new Exception( "Select one exact registry release." );
		}
		else if ( input.ContainsKey( "hash" ) ) throw new Exception( "Unexpected release hash." );
	}

	public void CheckModeration( JsonObject result )
	{
		if ( _moderation == "dependents" || NeedsPreview( _moderation ) || result.ContainsKey( "dependents" ) )
		{
			var ids = SuperuserJson.Texts( result, "dependents", 256, 48, "registry" );
			if ( result.ContainsKey( "dependentsTotal" ) )
			{
				var total = SuperuserJson.Long( result, "dependentsTotal", "registry" );
				if ( total < ids.Count || total > ids.Count != result["dependentsTruncated"].GetValue<bool>() )
					throw new Exception( "Invalid dependent module count." );
			}
			if ( result.ContainsKey( "dependentsIncomplete" ) ) result["dependentsIncomplete"].GetValue<bool>();
			var seen = new HashSet<string>();
			foreach ( var id in ids )
				if ( !SBCompiler.LegalId( id ) || !seen.Add( id ) ) throw new Exception( "Invalid dependent module list." );
		}
		if ( (_moderation == "security" || _moderation == "purge") != (result.ContainsKey( "security" ) && result["security"].GetValue<bool>()) )
			throw new Exception( "Unexpected security removal receipt." );
	}

	public static bool PublicRead( string op ) => op == "registry.list" || op == "registry.history" || op == "registry.resolve" || op == "registry.get" || op == "registry.reviews";
	public bool Resolving;

	public SBRegistryWire( string op, JsonObject input, SuperuserRemoteText text, string author, string viewer = "" )
	{
		if ( author == "" )
		{
			if ( !PublicRead( op ) ) throw new Exception( "This action requires a Registry account." );
			_author = "";
			_viewer = "";
		}
		else
		{
			if ( !Digest( author ) ) throw new Exception( "Invalid access selector." );
			_author = author.Substring( 0, 16 );
			if ( viewer != "" && !Identified( viewer ) ) throw new Exception( "Invalid registry viewer." );
			_viewer = viewer;
		}
		if ( op == "registry.mod" )
		{
			// The host supplies the RPC caller. A client cannot select a different principal on the server's key.
			if ( viewer == "" || input.ContainsKey( "viewer" ) ) throw new Exception( "An authenticated registry viewer is required." );
			Moderation( input );
			Operation = "mod";
			input["viewer"] = JsonValue.Create( viewer );
			Query = "d=" + text.Text64( input.ToJsonString() );
			if ( Query.Length > 7800 ) throw new Exception( "Moderation request too large." );
			return;
		}
		if ( op == "registry.resolve" )
		{
			Operation = "list";
			Resolving = true;
			var ids = SuperuserJson.Texts( input, "ids", 25, 48, op );
			if ( ids.Count == 0 ) throw new Exception( "Select a module." );
			foreach ( var id in ids ) if ( !SBCompiler.LegalId( id ) ) throw new Exception( "Invalid module ID." );
			Query = "resolve=" + text.Base64Url( text.Utf8( string.Join( ",", ids ) ) );
			if ( input["installed"] is not null )
			{
				var pins = SuperuserJson.Texts( input, "installed", 26, 113, op );
				foreach ( var pin in pins )
				{
					var pair = pin.Split( '@' );
					if ( pair.Length != 2 || !ids.Contains( pair[0] ) || !Digest( pair[1] ) ) throw new Exception( "Invalid installed release." );
				}
				if ( pins.Count != 0 ) Query += "&installed=" + text.Base64Url( text.Utf8( string.Join( ",", pins ) ) );
			}
			return;
		}
		if ( op == "registry.list" )
		{
			Operation = "list";
			var search = SuperuserJson.Text( input, "search", 64, op ).Trim();
			var category = SuperuserJson.Text( input, "category", 16, op );
			var verified = input["verified"].GetValue<bool>();
			Page = input["page"].GetValue<int>();
			if ( Page < 0 || Page > MaxPage || category != "" && !Category( category ) ) throw new Exception( "Invalid registry filter." );
			Query = "search=" + text.Base64Url( text.Utf8( search ) ) + "&category=" + category + "&verified=" + (verified ? "1" : "0") + "&page=" + Page;
			if ( input.ContainsKey( "favorites" ) && input["favorites"].GetValue<bool>() )
			{
				if ( _author == "" ) throw new Exception( "Favorites require a Registry account." );
				Query += "&favorites=1";
			}
			if ( input.ContainsKey( "publisher" ) )
			{
				var publisher = SuperuserJson.Text( input, "publisher", 48, op );
				if ( publisher != "" && !SBRegistryEntry.ValidPublisher( publisher ) ) throw new Exception( "Invalid publisher." );
				if ( publisher != "" ) Query += "&publisher=" + publisher;
			}
			return;
		}
		Id = SuperuserJson.Text( input, "id", 48, op );
		if ( !SuperuserKey.IsValid( Id ) || Id.Contains( '.' ) ) throw new Exception( "Invalid module ID." );
 		if ( op == "registry.reviews" )
 		{
 			Operation = "reviews";
 			_filter = SuperuserJson.Text( input, "filter", 4, op );
 			var sort = SuperuserJson.Text( input, "sort", 7, op );
 			Page = input["page"].GetValue<int>();
 			if ( Page < 0 || Page > MaxPage || _filter != "all" && _filter != "up" && _filter != "down" || sort != "helpful" && sort != "newest" )
 				throw new Exception( "Invalid review filter." );
 			Query = "id=" + Id + "&filter=" + _filter + "&sort=" + sort + "&page=" + Page;
 			return;
 		}
 		if ( op == "registry.review" )
 		{
 			Operation = "review";
 			Pin = SuperuserJson.Text( input, "hash", 64, op );
 			var vote = SuperuserJson.Text( input, "vote", 4, op );
 			var body = SuperuserJson.Text( input, "text", ReviewLimit, op ).Trim();
 			if ( !Digest( Pin ) || vote != "up" && vote != "down" || !ReviewText( body, true ) )
 				throw new Exception( "Invalid release review." );
 			_vote = vote == "up" ? 1 : -1;
 			Query = "id=" + Id + "&hash=" + Pin + "&vote=" + vote + "&text=" + text.Base64Url( text.Utf8( body ) );
 			return;
 		}
 		if ( op == "registry.helpful" )
 		{
 			Operation = "helpful";
 			_reviewKey = SuperuserJson.Text( input, "key", 32, op );
 			if ( !Hex( _reviewKey, 32 ) ) throw new Exception( "Invalid review key." );
 			_enabled = input["enabled"].GetValue<bool>();
 			Query = "id=" + Id + "&key=" + _reviewKey + "&enabled=" + (_enabled ? "1" : "0");
 			return;
 		}
		if ( op == "registry.rate" || op == "registry.subscribe" || op == "registry.visit" || op == "registry.stats" )
		{
			Operation = op.Substring( 9 );
			Query = "id=" + Id;
			if ( Operation == "rate" )
			{
				var vote = input["vote"].GetValue<int>();
				if ( vote < -1 || vote > 1 ) throw new Exception( "Choose a positive or negative vote, or remove your vote." );
				Query += "&vote=" + (vote == 1 ? "up" : vote < 0 ? "down" : "none") + "&favorite=" + (input["favorite"].GetValue<bool>() ? "1" : "0");
			}
			if ( Operation == "subscribe" ) Query += "&enabled=" + (input["enabled"].GetValue<bool>() ? "1" : "0");
			return;
		}
		if ( op == "registry.history" )
		{
			Operation = "list";
			Page = input["page"].GetValue<int>();
			if ( Page < 0 || Page > MaxPage ) throw new Exception( "Invalid history page." );
			Query = "history=" + Id + "&page=" + Page;
			return;
		}
		if ( op == "registry.get" )
		{
			Operation = "get";
			Pin = SuperuserJson.Text( input, "hash", 64, op );
			if ( !Digest( Pin ) ) throw new Exception( "Invalid module digest." );
			Query = "id=" + Id + "&hash=" + Pin;
			return;
		}
		if ( op != "registry.publish" ) throw new Exception( "Invalid registry operation." );
		Operation = "publish";
		var group = SuperuserJson.Text( input, "category", 16, op );
		Source = SuperuserJson.Text( input, "source", MaxSource, op );
		if ( !Category( group ) || Source == "" ) throw new Exception( "Invalid publication." );
		var bytes = text.Utf8( Source );
		if ( bytes.Length > MaxSource ) throw new Exception( "Project exceeds 96 KiB." );
		Pin = text.Hex( new SuperuserRemoteHash().Sha256( bytes ) );
		Query = "id=" + Id + "&category=" + group + "&hash=" + Pin;
		var compressed = SBRegistryPack.Smaller( bytes );
		_encoded = text.Base64Url( compressed ?? bytes );
		_codec = compressed is null ? "" : "&z=lz1";
		_text = text;
		_pieces = (_encoded.Length + PieceSize - 1) / PieceSize;
	}

	/// <summary>Check the submitted source map against the actual bundle. Only the single joined file leaves the host.</summary>
	public void Map( Dictionary<string, string> files )
	{
		if ( SBCompiler.Join( files ) != Source ) throw new Exception( "Project source mismatch." );
		_files = files.Keys.ToList();
		_files.Remove( "main.sbreen" );
		_files.Sort( ( a, b ) => string.CompareOrdinal( a, b ) );
		_files.Insert( 0, "main.sbreen" );
		_starts = new List<int>();
		var manifest = new JsonArray();
		var line = 1;
		foreach ( var name in _files )
		{
			var body = files[name];
			_starts.Add( line );
			for ( var i = 0; i < body.Length; i++ ) if ( body[i] == '\n' ) line++;
			line++;
			var file = new JsonObject();
			file["name"] = JsonValue.Create( name );
			file["length"] = JsonValue.Create( body.Length );
			manifest.Add( file );
		}
		_manifest = _text.Base64Url( _text.Utf8( manifest.ToJsonString() ) );
	}

	/// <summary>Bound every slice before decoding, then verify the compiler's canonical order and exact separators.</summary>
	public static Dictionary<string, string> Unpack( JsonObject result, string source )
	{
		var manifest = SuperuserJson.Array( result, "manifest", SBCompiler.MaximumFiles, "registry" );
		var files = new Dictionary<string, string>();
		var offset = 0;
		var previous = "";
		for ( var i = 0; i < manifest.Count; i++ )
		{
			var entry = SuperuserJson.Item( manifest, i, "registry" );
			var name = SuperuserJson.Text( entry, "name", 47, "registry" );
			var length = entry["length"].GetValue<int>();
			if ( i == 0 && name != "main.sbreen" || i > 1 && string.CompareOrdinal( name, previous ) <= 0 || files.ContainsKey( name ) )
				throw new Exception( "Invalid package order." );
			if ( length < 0 || length > source.Length - offset ) throw new Exception( "Invalid package size." );
			files[name] = source.Substring( offset, length );
			previous = name;
			offset += length + 1;
		}
		if ( SBCompiler.Join( files ) != source ) throw new Exception( "Invalid package contents." );
		return files;
	}

	public SuperuserRemoteRequest Next()
	{
		var request = new SuperuserRemoteRequest();
		request.Op = Operation;
		request.Query = Query;
		if ( _viewer != "" && Operation != "mod" ) request.Query += "&viewer=" + _viewer;
		if ( Operation != "publish" )
		{
			request.Query += _author == "" ? "&public=1" : "&a=" + _author;
			return request;
		}
		var start = _piece * PieceSize;
		var data = _encoded.Substring( start, Math.Min( PieceSize, _encoded.Length - start ) );
		if ( _manifest is null )
		{
			var main = new Dictionary<string, string>();
			main["main.sbreen"] = Source;
			Map( main );
		}
		request.Query += "&i=" + _piece + "&c=" + _pieces + "&d=" + data + "&m=" + _manifest + _codec + "&a=" + _author;
		return request;
	}

	/// <summary>Accept only sequential acknowledgements for this immutable upload. False means send the next piece.</summary>
	public bool Published( JsonObject result )
	{
		var done = result["done"].GetValue<bool>();
		var pending = result.ContainsKey( "pending" ) && result["pending"].GetValue<bool>();
		if ( !done )
		{
			if ( pending || ++_piece >= _pieces ) throw new Exception( "Missing publication receipt." );
			return false;
		}
		if ( _piece != _pieces - 1 ) throw new Exception( "Premature publication receipt." );
		if ( pending )
		{
			CheckIdentity( result );
			if ( result.ContainsKey( "version" ) ) throw new Exception( "A pending submission cannot have a release number." );
		}
		else CheckPin( result );
		return true;
	}

	void CheckIdentity( JsonObject result )
	{
		if ( result["id"].GetValue<string>() != Id || result["hash"].GetValue<string>() != Pin )
			throw new Exception( "Unexpected registry revision." );
	}

	public void CheckPin( JsonObject result )
	{
		CheckIdentity( result );
		if ( !Version( result["version"].GetValue<string>() ) ) throw new Exception( "Unexpected registry version." );
	}

 	static string CheckHelpful( JsonObject item )
 	{
 		var key = SuperuserJson.Text( item, "key", 32, "review" );
 		var helpful = item["helpful"].GetValue<int>();
 		var voted = item["voted"].GetValue<bool>();
 		if ( !Hex( key, 32 ) || helpful < 0 || voted && helpful == 0 ) throw new Exception( "Invalid helpful vote." );
 		return key;
 	}
 
 	public static bool ReviewText( string value, bool multiline )
 	{
 		if ( string.IsNullOrWhiteSpace( value ) || value.Length > (multiline ? ReviewLimit : 128) ) return false;
 		foreach ( var c in value )
 			if ( c == 127 || c < 32 && !(multiline && (c == '\t' || c == '\r' || c == '\n')) ) return false;
 		return true;
 	}
 
 	static string CheckReview( JsonObject item )
 	{
 		var key = CheckHelpful( item );
 		var name = SuperuserJson.Text( item, "author", 128, "review" );
 		var body = SuperuserJson.Text( item, "text", ReviewLimit, "review" );
 		if ( !ReviewText( name, false ) || !ReviewText( body, true )
 			|| !Version( SuperuserJson.Text( item, "version", 64, "review" ) ) || Timestamp( item, "at" ) == 0
 			|| item["mine"].GetValue<bool>() && item["voted"].GetValue<bool>() ) throw new Exception( "Invalid review." );
 		return key;
 	}
 
 	// All three paths are account-specific. Match the receipt to what was signed before forwarding it to the UI.
 	public void CheckReviews( JsonObject result )
 	{
 		if ( result["id"].GetValue<string>() != Id ) throw new Exception( "Unexpected review module." );
 		if ( Operation == "review" )
 		{
 			SBRegistryEntry.CheckRating( result );
 			if ( result["hash"].GetValue<string>() != Pin || result["vote"].GetValue<int>() != _vote || result["reviews"].GetValue<int>() < 1 )
 				throw new Exception( "Unexpected review receipt." );
 			return;
 		}
 		if ( Operation == "helpful" )
 		{
 			if ( CheckHelpful( result ) != _reviewKey || result["voted"].GetValue<bool>() != _enabled ) throw new Exception( "Unexpected helpful receipt." );
 			return;
 		}
 		var items = SuperuserJson.Array( result, "items", ReviewPageSize, "reviews" );
 		var total = result["total"].GetValue<int>();
 		var count = result["count"].GetValue<int>();
 		if ( count < 0 || total < count || _filter == "all" && count != total || items.Count != Math.Clamp( count - Page * ReviewPageSize, 0, ReviewPageSize ) )
 			throw new Exception( "Inconsistent review page." );
 		var ownKey = "";
 		if ( result["own"] is not null )
 		{
 			var own = SuperuserJson.Object( result, "own", "reviews" );
 			ownKey = CheckReview( own );
 			if ( !own["mine"].GetValue<bool>() || total == 0 ) throw new Exception( "Unexpected personal review." );
 			own["positive"].GetValue<bool>();
 		}
 		for ( var i = 0; i < items.Count; i++ )
 		{
 			var item = SuperuserJson.Item( items, i, "reviews" );
 			var key = CheckReview( item );
 			var positive = item["positive"].GetValue<bool>();
 			if ( _filter != "all" && positive != (_filter == "up") || result.ContainsKey( "own" ) && item["mine"].GetValue<bool>() != (key == ownKey) )
 				throw new Exception( "Unexpected review." );
 			for ( var j = 0; j < i; j++ )
 				if ( items[j]["key"].GetValue<string>() == key ) throw new Exception( "Duplicate review." );
 		}
 	}
 
	public JsonObject Refusal( JsonObject result )
	{
		var reply = new JsonObject();
		reply["ok"] = JsonValue.Create( false );
		var error = SuperuserJson.Text( result, "error", 1024, Operation );
		if ( Resolving && error == "Unknown or repeated request parameter." )
			error = "This registry does not support dependency checks yet. Installed modules keep running. Try again later.";
		reply["error"] = JsonValue.Create( error );
		if ( Resolving && SBReleasePlan.Incomplete( result ) ) reply["status"] = JsonValue.Create( 413 );
		if ( result["banned"] is not null && result["banned"].GetValue<bool>() ) reply["banned"] = JsonValue.Create( true );
		if ( result["role"] is not null )
		{
			var role = SuperuserJson.Text( result, "role", 16, Operation );
			reply["role"] = JsonValue.Create( role == "moderator" || role == "admin" ? role : "" );
		}
		if ( Operation != "publish" || result["diagnostics"] is null ) return reply;
		var issues = SuperuserJson.Array( result, "diagnostics", 64, Operation );
		var mapped = new JsonArray();
		for ( var i = 0; i < issues.Count; i++ )
		{
			var issue = SuperuserJson.Item( issues, i, Operation );
			var line = Math.Clamp( issue["line"].GetValue<int>(), 1, Source.Length + 1 );
			var file = "main.sbreen";
			if ( _starts is not null )
			{
				var index = _starts.Count - 1;
				while ( index > 0 && line < _starts[index] ) index--;
				line -= _starts[index] - 1;
				file = _files[index];
			}
			var item = new JsonObject();
			item["file"] = JsonValue.Create( file );
			item["line"] = JsonValue.Create( line );
			item["column"] = JsonValue.Create( Math.Clamp( issue["column"].GetValue<int>(), 1, Source.Length + 1 ) );
			item["severity"] = JsonValue.Create( issue["severity"].GetValue<string>() == "warning" ? "warning" : "error" );
			item["message"] = JsonValue.Create( SuperuserJson.Text( issue, "message", 1024, Operation ) );
			mapped.Add( item );
		}
		reply["diagnostics"] = mapped;
		return reply;
	}
}
