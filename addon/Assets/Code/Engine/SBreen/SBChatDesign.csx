/// <summary>Only a module that opted into a chat design can publish it. Resolve assignments here, not on the receiving client.</summary>
public sealed class SBChatDesign
{
	SBDesign _source;
	Dictionary<string, string> _players = new Dictionary<string, string>();
	Dictionary<string, string> _roles = new Dictionary<string, string>();
	string _permission;
	string _rank;

	public static void Seed( SBInstance module, Dictionary<string, string> defaults )
	{
		if ( !module.Program.Capabilities.Contains( "gui.chatPreview" ) ) return;
		foreach ( var spec in module.Program.Ui )
		{
			if ( spec.Kind != "ui.chatbox" ) continue;
			var settings = new Dictionary<string, string>();
			foreach ( var option in module.Program.Settings )
			{
				var id = module.Program.Id + "." + option.Name;
				var registry = module.State.Settings.Registry;
				if ( registry.Definition( id )?.Module == module.Program.Id ) settings["settings." + option.Name] = registry.Value( id );
			}
			var snapshot = SBChatLayout.Project( spec, settings );
			foreach ( var name in SBChatLayout.Keys.Split( ',' ) )
				if ( snapshot.ContainsKey( name ) ) defaults[name] = SuperuserJson.Text( snapshot, name, 256, "chat" );
			return;
		}
	}

	public SBChatDesign( SBDesign source, JsonObject layout )
	{
		_source = source;
		SBChatSurface.Project( layout, source );
		_permission = source.Get( "mediaPermission" ).Trim();
		_rank = source.Get( "mediaRank" ).Trim();
		for ( int i = 0; i < 32; i++ )
		{
			var key = "style." + i + ".";
			var target = source.Get( key + "target" ).Trim();
			if ( target == "" ) continue;
			if ( SuperuserSteamId.IsValid( target ) ) _players[target] = key;
			else if ( SuperuserKey.IsValid( target ) ) _roles[target] = key;
		}
	}

	public void Routes( SBInstance module, Dictionary<string, SBChatChannel> channels, HashSet<string> reserved, HashSet<string> names )
	{
		// Fixed declarations always win. Invalid/disabled routes must never turn into public lines.
		for ( int i = 0; i < SBChatLayout.MaxChannels; i++ )
		{
			var key = "route." + i + ".";
			var prefix = _source.Get( key + "prefix" );
			var id = _source.Get( key + "name" ).Trim().ToLowerInvariant();
			if ( id == "" || !SBChatText.Prefix( prefix ) ) continue;
			reserved.Add( prefix );
			var permission = _source.Get( key + "permission" ).Trim();
			if ( channels.Count >= SBChatLayout.MaxChannels || channels.ContainsKey( prefix ) || !SBChatText.Channel( id ) || !names.Add( id ) ) continue;
			var color = _source.Get( key + "color" );
			channels[prefix] = new SBChatChannel { Module = module, Prefix = prefix, Permission = permission, Name = id,
				Color = SBChatLayout.Color( color ) ? color : "accent" };
		}
	}

	// Breadth first, in the rank's declared parent order, including diamonds only once.
	List<string> Lineage( SuperuserHostState state, string id )
	{
		var ranks = new List<string> { state.Resolver.RankGroup( id ) };
		for ( int i = 0; i < ranks.Count; i++ )
		{
			var group = state.Data.Ranks.Group( ranks[i] );
			if ( group is null ) continue;
			foreach ( var parent in group.Parents() ) if ( !ranks.Contains( parent ) ) ranks.Add( parent );
		}
		return ranks;
	}

	public bool MayPost( SuperuserHostState state, string id )
	{
		if ( id is null ) return false;
		if ( _permission != "" && (!state.IsPermission( _permission ) || !state.Has( id, _permission )) ) return false;
		return _rank == "" || Lineage( state, id ).Contains( _rank );
	}

	void Merge( JsonObject packet, string key )
	{
		var ink = _source.Get( key + "ink" );
		var fill = _source.Get( key + "fill" );
		var glow = _source.Get( key + "glow" );
		var badge = _source.Get( key + "badge" );
		if ( SuperuserPrefixColor.ParseHex( ink ) >= 0 ) packet["nameInk"] = JsonValue.Create( ink );
		if ( SuperuserPrefixColor.ParseHex( fill ) >= 0 ) packet["bubble"] = JsonValue.Create( fill );
		if ( SuperuserPrefixColor.ParseHex( glow ) >= 0 ) packet["glow"] = JsonValue.Create( glow );
		if ( badge != "" ) packet["badge"] = JsonValue.Create( SBChatText.Clean( badge, 32 ) );
	}

	public void Decorate( SuperuserHostState state, string id, JsonObject packet )
	{
		packet["rankTitle"] = JsonValue.Create( SBChatText.Clean( SuperuserMenuJson.Title( state, state.Resolver.RankGroup( id ) ), 64 ) );
		if ( _roles.Count > 0 )
		{
			var ranks = Lineage( state, id );
			for ( int i = ranks.Count - 1; i >= 0; i-- ) if ( _roles.ContainsKey( ranks[i] ) ) Merge( packet, _roles[ranks[i]] );
		}
		if ( _players.ContainsKey( id ) ) Merge( packet, _players[id] );
	}
}
