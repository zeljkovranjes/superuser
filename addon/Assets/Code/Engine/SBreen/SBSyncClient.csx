/// <summary>Shared by GUI programs and live admin labels. Only SBHub's host-checked RPC supplies updates.</summary>
public sealed class SBSyncClient
{
	Dictionary<string, SBSyncCache> _modules = new Dictionary<string, SBSyncCache>();
	SBSyncCache _empty = new SBSyncCache();

	public void Clear() => _modules.Clear();

	public string Read( string module, string subject, string name ) => _modules.ContainsKey( module ) ? _modules[module].Read( subject, name ) : "";

	public SBValue Call( SBProgram program, string name, List<SBValue> args, string viewerId )
	{
		var cache = _modules.ContainsKey( program.Id ) ? _modules[program.Id] : _empty;
		return cache.Call( program, name, args, viewerId );
	}

	public void Receive( string module, string packet )
	{
		if ( !SBCompiler.LegalId( module ) || packet is null || packet.Length > SBSyncView.PacketSize ) return;
		if ( packet == "" ) { _modules.Remove( module ); return; }
		if ( !_modules.ContainsKey( module ) )
		{
			if ( _modules.Count >= SuperuserModuleSwitches.MaximumModules ) return;
			_modules.Add( module, new SBSyncCache() );
		}
		var changes = _modules[module].Apply( packet );
		var hub = SBHub.Find();
		if ( hub is null ) return;
		for ( var i = 0; i < changes.Count; i += 2 ) hub.Gui.State( module, changes[i], changes[i + 1] );
	}
}
