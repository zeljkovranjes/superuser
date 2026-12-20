/// <summary>Named server profiles. An unmounted item is dormant, not lost on an unrelated save.</summary>
public sealed class SBStatBook
{
	public string Active;
	public List<string> Names = new List<string>();
	Dictionary<string, SBStatProfile> _profiles = new Dictionary<string, SBStatProfile>();
	public SBStatProfile Current => _profiles[Active];

	void Add( string name, SBStatProfile profile )
	{
		if ( !SBStatConfig.Profile( name ) || Names.Count >= 16 ) throw new Exception( "Use up to 16 profiles with names of 1 to 32 letters, digits, spaces, - or _." );
		foreach ( var other in Names ) if ( other.ToLowerInvariant() == name.ToLowerInvariant() ) throw new Exception( "That profile already exists." );
		Names.Add( name );
		_profiles.Add( name, profile );
	}

	public static SBStatBook Load( List<string> initial, string text )
	{
		var result = new SBStatBook();
		if ( text is null )
		{
			foreach ( var name in initial ) result.Add( name, new SBStatProfile() );
			result.Active = initial[0];
			return result;
		}
		var data = SuperuserJson.Parse( text );
		SuperuserJson.Fields( data, "version,active,profiles", "stats" );
		if ( SuperuserJson.Long( data, "version", "stats" ) != 1 ) throw new Exception( "Unsupported stat profile version." );
		var profiles = SuperuserJson.Array( data, "profiles", 16, "stats" );
		for ( int i = 0; i < profiles.Count; i++ )
		{
			var row = SuperuserJson.Item( profiles, i, "stats" );
			SuperuserJson.Fields( row, "name,changes", "stats" );
			result.Add( SuperuserJson.Text( row, "name", 32, "stats" ), new SBStatProfile { Changes = SBStatWire.ReadChanges( row ) } );
		}
		result.Active = SuperuserJson.Text( data, "active", 32, "stats" );
		if ( !result.Names.Contains( result.Active ) ) throw new Exception( "Missing active stat profile." );
		return result;
	}

	public string Save()
	{
		var profiles = new JsonArray();
		foreach ( var name in Names )
		{
			var row = new JsonObject();
			row["name"] = JsonValue.Create( name );
			row["changes"] = SBStatWire.Changes( _profiles[name].Changes );
			if ( row.ToJsonString().Length > SBStatWire.MaxImport ) throw new Exception( "That profile exceeds the export limit." );
			profiles.Add( row );
		}
		var data = new JsonObject();
		data["version"] = JsonValue.Create( 1 );
		data["active"] = JsonValue.Create( Active );
		data["profiles"] = profiles;
		var text = data.ToJsonString();
		if ( text.Length > SuperuserModuleData.MaximumLength ) throw new Exception( "Stat profile storage is full." );
		return text;
	}

	// A Workshop update can make an override redundant. Never re-save it as a pinned default.
	public void Rebase( Dictionary<string, SBStatItem> catalog )
	{
		foreach ( var profile in _profiles.Values )
		{
			foreach ( var id in profile.Changes.Keys.ToList() )
			{
				if ( !catalog.ContainsKey( id ) ) continue;
				var row = profile.Changes[id];
				foreach ( var key in row.Keys.ToList() )
				{
					var field = catalog[id].Field( key );
					if ( field is not null && field.Valid( row[key] ) && field.Normalize( row[key] ) == field.Default ) row.Remove( key );
				}
				if ( row.Count == 0 ) profile.Changes.Remove( id );
			}
		}
	}

	// Refresh against current provider defaults, never against already modified instances.
	// Leave removed items or fields on disk so re-mounting can recover their overrides.
	public SBStatProfile Live( Dictionary<string, SBStatItem> catalog )
	{
		var result = new SBStatProfile();
		foreach ( var id in Current.Changes.Keys )
		{
			if ( !catalog.ContainsKey( id ) ) continue;
			var row = new Dictionary<string, string>();
			var values = Current.Changes[id];
			foreach ( var key in values.Keys )
			{
				var field = catalog[id].Field( key );
				if ( field is null || !field.Valid( values[key] ) ) continue;
				var value = field.Normalize( values[key] );
				if ( value != field.Default ) row.Add( key, value );
			}
			if ( row.Count != 0 ) result.Changes.Add( id, row );
		}
		return result;
	}

	public SBStatBook Draft( string operation, string id )
	{
		var next = new SBStatBook { Active = Active };
		foreach ( var name in Names )
		{
			if ( operation == "delete" && name == id ) continue;
			next.Names.Add( name );
			next._profiles.Add( name, _profiles[name] );
		}
		if ( operation == "copy" || operation == "import" )
		{
			next.Add( id, operation == "copy" ? Current.Copy() : new SBStatProfile() );
			next.Active = id;
		}
		else if ( operation == "select" || operation == "delete" )
		{
			if ( !Names.Contains( id ) ) throw new Exception( "Profile not found." );
			if ( operation == "select" ) next.Active = id;
			else if ( id == Active || id == Names[0] ) throw new Exception( "Cannot delete the active or primary profile." );
		}
		else next._profiles[Active] = Current.Copy();
		return next;
	}
}
