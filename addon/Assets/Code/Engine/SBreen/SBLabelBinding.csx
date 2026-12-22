/// <summary>A compiled, host-owned reference. Never use the most recent signal as a player's identity.</summary>
public sealed class SBLabelBinding
{
	SBInstance _provider;
	string _key;

	public static SBLabelBinding Find( SuperuserHostState state, string reference )
	{
		var parts = reference == "" ? null : reference.Split( '/' );
		foreach ( var module in state.Modules.Scripts.Active )
		{
			var program = module.Program;
			if ( module.Failed || program.Labels.Count == 0 ) continue;
			if ( parts is not null && (parts.Length != 2 || !SBHooks.Names( parts[0], program )) ) continue;
			var key = parts is null ? program.PlayerTag : parts[1];
			if ( program.Labels.Contains( key ) ) return new SBLabelBinding { _provider = module, _key = key };
		}
		return null;
	}

	/// <summary>A module that asks from inside a handler passes the script calls it already has open.</summary>
	public string Resolve( string id, int open = 0 )
	{
		if ( !_provider.Listens( "label.resolve" ) || !SuperuserSteamId.IsValid( id ) ) return "";
		return _provider.Styles.Query( _key, id, open );
	}
}
