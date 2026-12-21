/// <summary>Sandbox checks noclip on the owning client. Send only the specific permission, never an admin grant.</summary>
public sealed class SBGameNoclip
{
	SuperuserRankResolver _resolver;
	int _version;
	HashSet<PlayerData> _grants = new HashSet<PlayerData>();
	List<string> _denied = new List<string>();

	// The host's native CanNoclip reads engine claims, not the permission list it replicates to the client.
	public static bool Allowed( SuperuserHostState state, Connection owner )
	{
		if ( !SuperuserSettings.RankNoclip( state ) ) return ServerSettings.CanNoclip( owner );
		var rule = state.Data.Settings.NoclipFor( state.Settings.Ranks( state, owner ) );
		return rule is null ? ServerSettings.CanNoclip( owner ) : rule == "true";
	}

	public void PlayersChanged() => _resolver = null;

	public void Left( PlayerData data )
	{
		_grants.Remove( data );
		PlayersChanged();
	}

	public void Update( SuperuserSandboxAdapter adapter, SuperuserHostState state, bool watch )
	{
		if ( !watch && _resolver == state.Resolver && _version == state.Settings.Version ) return;
		_resolver = state.Resolver;
		_version = state.Settings.Version;
		var saved = state.Data.Settings.Find( SuperuserSettingsFiles.GameModule );
		if ( saved is null || !saved.HasOverrides( SuperuserSettingsFiles.AllowNoclip ) || !SuperuserSettings.RankNoclip( state ) )
		{
			if ( _grants.Count > 0 || adapter.NoNoclip != "" ) Clear( adapter );
			return;
		}

		_denied.Clear();
		foreach ( var data in adapter.Scene.GetAllComponents<PlayerData>() )
		{
			var owner = data.Network.Owner;
			if ( owner is null ) continue;
			var rule = state.Data.Settings.NoclipFor( state.Settings.Ranks( state, owner ) );
			if ( rule == "false" ) _denied.Add( owner.Id.ToString() );
			if ( rule != "true" )
			{
				if ( _grants.Remove( data ) ) Revoke( data );
				continue;
			}
			// Sandbox can rebuild this list after a join, permission refresh or host migration.
			if ( Permissions.Has( owner, ServerSettings.Noclip ) || data.Permissions.Contains( ServerSettings.Noclip ) ) continue;
			data.Permissions.Add( ServerSettings.Noclip );
			_grants.Add( data );
		}
		var denied = string.Join( ",", _denied );
		if ( denied != adapter.NoNoclip ) adapter.NoNoclip = denied;
	}

	static void Revoke( PlayerData data )
	{
		if ( !data.IsValid() || data.Network.Owner is null || data.Network.Owner.HasPermission( ServerSettings.Noclip ) ) return;
		data.Permissions.Remove( ServerSettings.Noclip );
	}

	public void Clear( SuperuserSandboxAdapter adapter )
	{
		if ( SuperuserHost.IsHostMachine() )
		{
			foreach ( var data in _grants ) Revoke( data );
			if ( adapter.NoNoclip != "" ) adapter.NoNoclip = "";
		}
		_grants.Clear();
		_resolver = null;
	}
}
