/// <summary>
/// One change to the rank definitions, as the journal holds it (owners only make these): a group's whole definition
/// (appearance, immunity, parents, its own allowed and denied keys, optionally both limits) or its deletion, a permission key allowed, denied or unset
/// for one player directly, or a rank's longest ban or gag. Each carries the full result, so applying it again (the
/// journal replaying after a crash) changes nothing more. A definition that breaks the ranks (a missing parent, a
/// cycle) is refused and leaves them as they were.
/// </summary>
public sealed class SuperuserRankEdit
{
	public const string GroupType = "group";
	public const string GrantType = "grant";
	public const string LimitType = "limit";

	string _type;
	string _id;
	bool _delete;
	string _displayName = "";
	string _colorHex = "";
	bool _withLimits;
	SuperuserDuration _ban;
	SuperuserDuration _gag;
	// Live duplicate and restore must create a new rank. Replay instead reapplies the captured result.
	bool _newOnly;
	int _immunity;
	List<string> _parents;
	List<string> _allowed;
	List<string> _denied;
	string _key = "";
	SuperuserPermissionEffect _effect;
	SuperuserModerationKind _kind;
	string _length = "";

	SuperuserRankEdit( string type, string id )
	{
		_type = type;
		_id = id ?? "";
	}

	public string Type => _type;

	/// <summary>Group <paramref name="id"/> becomes exactly this (created when new).</summary>
	public static SuperuserRankEdit Define( string id, int immunity, List<string> parents, List<string> allowed, List<string> denied )
	{
		var edit = new SuperuserRankEdit( GroupType, id );
		edit._immunity = immunity;
		edit._parents = parents.ToList();
		edit._allowed = allowed.ToList();
		edit._denied = denied.ToList();
		return edit;
	}

	/// <summary>The current definition of a group, to change one part of it.</summary>
	public static SuperuserRankEdit Of( SuperuserGroup group )
	{
		var edit = new SuperuserRankEdit( GroupType, group.Id );
		edit._immunity = group.Immunity;
		edit._displayName = group.DisplayName;
		edit._colorHex = group.ColorHex;
		edit._parents = group.Parents();
		edit._allowed = new List<string>();
		edit._denied = new List<string>();
		foreach ( var key in group.Permissions.Keys() )
		{
			if ( group.Permissions.Effect( key ) == SuperuserPermissionEffect.Allow ) edit._allowed.Add( key );
			else edit._denied.Add( key );
		}

		return edit;
	}

	/// <summary>Capture the definition and both limits together, without resolving the source again at replay.</summary>
	public static SuperuserRankEdit Snapshot( SuperuserGroup group, SuperuserRankLimits limits )
	{
		var edit = Of( group );
		edit._newOnly = true;
		edit._withLimits = true;
		edit._ban = limits.Limit( group.Id, SuperuserModerationKind.Ban );
		edit._gag = limits.Limit( group.Id, SuperuserModerationKind.VoiceGag );
		return edit;
	}

	/// <summary>A new rank with its own title and no members. Owners are never a group to copy.</summary>
	public static SuperuserRankEdit Duplicate( SuperuserData data, string id, string sourceId )
	{
		var source = data.Ranks.Group( sourceId );
		if ( source is null || sourceId == SuperuserGroup.OwnerId ) return null;
		var edit = Snapshot( source, data.Punishment.Limits );
		edit._id = id;
		edit._displayName = "";
		return edit;
	}

	public static SuperuserRankEdit Delete( string id )
	{
		var edit = new SuperuserRankEdit( GroupType, id );
		edit._delete = true;
		edit._withLimits = true;
		edit._parents = new List<string>();
		edit._allowed = new List<string>();
		edit._denied = new List<string>();
		return edit;
	}

	/// <summary>Player <paramref name="steamId"/> gets <paramref name="key"/> allowed or denied directly, or loses the entry (Unset).</summary>
	public static SuperuserRankEdit Grant( string steamId, string key, SuperuserPermissionEffect effect )
	{
		var edit = new SuperuserRankEdit( GrantType, steamId );
		edit._key = key ?? "";
		edit._effect = effect;
		return edit;
	}

	/// <summary>Rank <paramref name="id"/>'s longest ban or gag becomes <paramref name="length"/> ("" for no limit).</summary>
	public static SuperuserRankEdit Limit( string id, SuperuserModerationKind kind, string length )
	{
		var edit = new SuperuserRankEdit( LimitType, id );
		edit._kind = kind;
		edit._length = length ?? "";
		return edit;
	}

	// Allowed, then denied; within each the given order
	public SuperuserRankEdit Allow( string key ) => With( key, SuperuserPermissionEffect.Allow );
	public SuperuserRankEdit Deny( string key ) => With( key, SuperuserPermissionEffect.Deny );
	public SuperuserRankEdit Unset( string key ) => With( key, SuperuserPermissionEffect.Unset );

	// Definitions are immutable to callers; copy only lists the new edit changes.
	SuperuserRankEdit Copy()
	{
		var edit = new SuperuserRankEdit( GroupType, _id );
		edit._immunity = _immunity;
		edit._displayName = _displayName;
		edit._colorHex = _colorHex;
		edit._parents = _parents;
		edit._allowed = _allowed;
		edit._denied = _denied;
		edit._newOnly = _newOnly;
		edit._withLimits = _withLimits;
		edit._ban = _ban;
		edit._gag = _gag;
		return edit;
	}

	SuperuserRankEdit With( string key, SuperuserPermissionEffect effect )
	{
		var edit = Copy();
		edit._allowed = _allowed.ToList();
		edit._denied = _denied.ToList();
		edit._allowed.Remove( key );
		edit._denied.Remove( key );
		if ( effect == SuperuserPermissionEffect.Allow ) edit._allowed.Add( key );
		if ( effect == SuperuserPermissionEffect.Deny ) edit._denied.Add( key );
		return edit;
	}

	public SuperuserRankEdit WithImmunity( int immunity )
	{
		var edit = Copy();
		edit._immunity = immunity;
		return edit;
	}

	public SuperuserRankEdit WithParents( List<string> parents )
	{
		var edit = Copy();
		edit._parents = parents.ToList();
		return edit;
	}

	public SuperuserRankEdit WithDisplayName( string name )
	{
		var edit = Copy();
		edit._displayName = name;
		return edit;
	}

	public SuperuserRankEdit WithColorHex( string color )
	{
		var edit = Copy();
		edit._colorHex = color?.ToLowerInvariant();
		return edit;
	}

	/// <summary>A definition including limits must be writable in both documents before anything changes.</summary>
	public string WriteProblem( SuperuserData data )
	{
		if ( _type == LimitType ) return data.WriteProblem( SuperuserPunishmentFormat.Kind );
		return data.WriteProblem( SuperuserRanksFormat.Kind ) ?? (_withLimits ? data.WriteProblem( SuperuserPunishmentFormat.Kind ) : null);
	}

	/// <summary>Why <see cref="Apply"/> would refuse now, or null; changes nothing.</summary>
	public string Check( SuperuserData data )
	{
		var unsaved = WriteProblem( data );
		if ( unsaved is not null ) return unsaved;
		if ( _type == LimitType ) return data.Ranks.Group( _id ) is null ? $"There is no rank '{_id}'." : Length() is null && _length != "" ? $"'{_length}' isn't a length." : null;
		if ( _type == GrantType ) return CheckGrant( data.Ranks );
		return _delete ? data.Ranks.RemovalProblem( _id ) : CheckDefinition( data );
	}

	string CheckGrant( SuperuserRanks ranks )
	{
		if ( !SuperuserSteamId.IsValid( _id ) ) return $"'{_id}' isn't a Steam ID.";
		if ( !SuperuserKey.IsValid( _key ) ) return $"'{_key}' isn't a permission key.";
		if ( ranks.User( _id ) is null && _effect != SuperuserPermissionEffect.Unset && ranks.Users().Count >= SuperuserRanks.MaximumUsers )
			return $"At most {SuperuserRanks.MaximumUsers} stored players.";
		return null;
	}

	string CheckDefinition( SuperuserData data )
	{
		var existing = data.Ranks.Group( _id );
		if ( _newOnly && existing is not null ) return $"Rank '{_id}' already exists.";
		if ( existing is null && _id == SuperuserRankResolver.Console ) return "The server console is not a rank.";
		var problem = data.Ranks.DefinitionProblem( _id, _parents );
		if ( problem is not null ) return problem;
		if ( _immunity < 0 || _immunity > SuperuserGroup.MaximumImmunity ) return $"Immunity must be 0-{SuperuserGroup.MaximumImmunity}.";
		if ( !SuperuserGroup.ValidDisplayName( _displayName ) ) return $"A rank name must be at most {SuperuserGroup.MaximumDisplayNameLength} visible characters.";
		if ( !SuperuserGroup.ValidColorHex( _colorHex ) ) return "A rank color must be #rrggbb or empty.";
		if ( _allowed.Count + _denied.Count > SuperuserPermissionEntries.MaximumEntries ) return $"More than {SuperuserPermissionEntries.MaximumEntries} permission entries.";
		foreach ( var key in _allowed )
			if ( !SuperuserKey.IsValid( key ) ) return $"'{key}' isn't a permission key.";
		foreach ( var key in _denied )
			if ( !SuperuserKey.IsValid( key ) ) return $"'{key}' isn't a permission key.";
		if ( !_withLimits ) return null;

		var limits = data.Punishment.Limits;
		var total = limits.Count;
		if ( limits.Limit( _id, SuperuserModerationKind.Ban ) is not null ) total--;
		if ( limits.Limit( _id, SuperuserModerationKind.VoiceGag ) is not null ) total--;
		if ( _ban is not null ) total++;
		if ( _gag is not null ) total++;
		return total > SuperuserRankLimits.MaximumLimits ? $"At most {SuperuserRankLimits.MaximumLimits} rank limits." : null;
	}

	/// <summary>Makes the change and marks what it changed for saving. Null when done or already in place, else why not (nothing changed).</summary>
	public string Apply( SuperuserData data )
	{
		try
		{
			if ( _type == LimitType ) return ApplyLimit( data );
			var problem = _type == GrantType ? ApplyGrant( data.Ranks ) : ApplyGroup( data );
			if ( problem is not null ) return problem;
			data.MarkRanks();
			if ( _withLimits ) ApplyLimits( data );
			return null;
		}
		catch ( Exception e )
		{
			return e.Message;
		}
	}

	// Clear missing limits first: a replacement at the cap must never need a spare slot.
	void ApplyLimits( SuperuserData data )
	{
		var limits = data.Punishment.Limits;
		if ( _ban is null ) limits.Clear( _id, SuperuserModerationKind.Ban );
		if ( _gag is null ) limits.Clear( _id, SuperuserModerationKind.VoiceGag );
		if ( _ban is not null ) limits.Set( _id, SuperuserModerationKind.Ban, _ban );
		if ( _gag is not null ) limits.Set( _id, SuperuserModerationKind.VoiceGag, _gag );
		data.MarkPunishment();
	}

	string ApplyLimit( SuperuserData data )
	{
		var limits = data.Punishment.Limits;
		var length = Length();
		if ( _length == "" ) limits.Clear( _id, _kind );
		else if ( length is null ) return $"'{_length}' isn't a length.";
		else limits.Set( _id, _kind, length );
		data.MarkPunishment();
		return null;
	}

	SuperuserDuration Length()
	{
		try
		{
			return SuperuserDuration.Parse( _length );
		}
		catch ( Exception )
		{
			return null;
		}
	}

	string ApplyGrant( SuperuserRanks ranks )
	{
		var user = ranks.User( _id );
		if ( user is null )
		{
			if ( _effect == SuperuserPermissionEffect.Unset ) return null;
			user = new SuperuserRankUser( _id );
			ranks.AddUser( user );
		}

		user.Permissions.Set( _key, _effect );
		return ranks.Validate();
	}

	// The group becomes exactly this definition, or stays as it was when the ranks would break
	string ApplyGroup( SuperuserData data )
	{
		var ranks = data.Ranks;
		var group = ranks.Group( _id );
		if ( _delete )
		{
			if ( group is null ) return null;
			var refused = ranks.RemoveGroup( _id );
			return refused ?? ranks.Validate();
		}

		var problem = CheckDefinition( data );
		if ( problem is not null ) return problem;
		if ( group is null )
		{
			group = new SuperuserGroup( _id, _immunity );
			Shape( group );
			ranks.AddGroup( group );
		}
		else Shape( group );
		return ranks.Validate();
	}

	void Shape( SuperuserGroup group )
	{
		if ( group.Immunity != _immunity ) group.SetImmunity( _immunity );
		group.SetAppearance( _displayName, _colorHex );
		foreach ( var parent in group.Parents() )
			if ( !_parents.Contains( parent ) ) group.RemoveParent( parent );
		foreach ( var parent in _parents ) group.Inherit( parent );
		foreach ( var key in group.Permissions.Keys() )
			if ( !_allowed.Contains( key ) && !_denied.Contains( key ) ) group.Permissions.Set( key, SuperuserPermissionEffect.Unset );
		foreach ( var key in _allowed )
			if ( group.Permissions.Effect( key ) != SuperuserPermissionEffect.Allow ) group.Allow( key );
		foreach ( var key in _denied )
			if ( group.Permissions.Effect( key ) != SuperuserPermissionEffect.Deny ) group.Deny( key );
	}

	public JsonObject Write()
	{
		var json = new JsonObject();
		json["type"] = JsonValue.Create( _type );
		json["id"] = JsonValue.Create( _id );
		if ( _type == GroupType )
		{
			json["delete"] = JsonValue.Create( _delete ? 1 : 0 );
			json["immunity"] = JsonValue.Create( _immunity );
			json["parents"] = SuperuserJson.TextArray( _parents );
			json["allowed"] = SuperuserJson.TextArray( _allowed );
			json["denied"] = SuperuserJson.TextArray( _denied );
			SuperuserRanksFormat.WriteAppearance( json, _displayName, _colorHex );
			if ( _withLimits )
			{
				json["ban"] = JsonValue.Create( _ban is null ? "" : _ban.Text() );
				json["gag"] = JsonValue.Create( _gag is null ? "" : _gag.Text() );
			}
		}

		if ( _type == GrantType )
		{
			json["key"] = JsonValue.Create( _key );
			json["effect"] = JsonValue.Create( _effect == SuperuserPermissionEffect.Allow ? "allow" : _effect == SuperuserPermissionEffect.Deny ? "deny" : "unset" );
		}

		if ( _type == LimitType )
		{
			json["kind"] = JsonValue.Create( SuperuserModerationFormat.KindName( _kind ) );
			json["length"] = JsonValue.Create( _length );
		}

		return json;
	}

	/// <summary>Reads an edit the journal holds; throws naming what is wrong.</summary>
	public static SuperuserRankEdit Read( JsonObject json, string where )
	{
		var type = SuperuserJson.Text( json, "type", SuperuserKey.MaximumLength, where );
		var id = SuperuserJson.Text( json, "id", SuperuserKey.MaximumLength, where );
		var most = SuperuserPermissionEntries.MaximumEntries;
		switch ( type )
		{
			case GroupType:
				var limits = json.ContainsKey( "ban" );
				SuperuserJson.Fields( json, "type,id,delete,immunity,parents,allowed,denied" + SuperuserRanksFormat.AppearanceFields( json ) + (limits ? ",ban,gag" : ""), where );
				if ( SuperuserJson.Long( json, "delete", where ) == 1 )
				{
					var deleted = Delete( id );
					deleted._withLimits = limits;
					return deleted;
				}
				var immunity = SuperuserJson.Long( json, "immunity", where );
				if ( immunity < 0 || immunity > SuperuserGroup.MaximumImmunity ) throw new Exception( $"{where}: 'immunity' is out of range." );
				var edit = new SuperuserRankEdit( GroupType, id );
				edit._immunity = (int)immunity;
				edit._parents = SuperuserJson.Texts( json, "parents", SuperuserGroup.MaximumParents, SuperuserKey.MaximumLength, where );
				edit._allowed = SuperuserJson.Texts( json, "allowed", most, SuperuserKey.MaximumLength, where );
				edit._denied = SuperuserJson.Texts( json, "denied", most, SuperuserKey.MaximumLength, where );
				edit._displayName = SuperuserRanksFormat.ReadDisplayName( json, where );
				edit._colorHex = SuperuserRanksFormat.ReadColorHex( json, where );
				if ( limits )
				{
					edit._withLimits = true;
					edit._ban = ReadLimit( json, "ban", where );
					edit._gag = ReadLimit( json, "gag", where );
				}
				return edit;
			case GrantType:
				SuperuserJson.Fields( json, "type,id,key,effect", where );
				var effect = SuperuserJson.Text( json, "effect", 8, where );
				return Grant( id, SuperuserJson.Text( json, "key", SuperuserKey.MaximumLength, where ),
					effect == "allow" ? SuperuserPermissionEffect.Allow : effect == "deny" ? SuperuserPermissionEffect.Deny : SuperuserPermissionEffect.Unset );
			case LimitType:
				SuperuserJson.Fields( json, "type,id,kind,length", where );
				return Limit( id, SuperuserModerationFormat.KindOf( SuperuserJson.Text( json, "kind", SuperuserKey.MaximumLength, where ), where ),
					SuperuserJson.Text( json, "length", SuperuserKey.MaximumLength, where ) );
		}

		throw new Exception( $"{where}: unknown rank edit '{type}'." );
	}

	static SuperuserDuration ReadLimit( JsonObject json, string key, string where )
	{
		var text = SuperuserJson.Text( json, key, SuperuserKey.MaximumLength, where );
		if ( text == "" ) return null;
		var limit = SuperuserDuration.Parse( text );
		if ( limit is null ) throw new Exception( $"{where}: invalid '{key}' limit." );
		return limit;
	}
}
