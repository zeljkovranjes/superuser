/// <summary>One bounded queue per host. Flush after command dispatch so listeners never borrow caller authority.</summary>
public sealed class SBSignals
{
	List<SBInstance> _sources = new List<SBInstance>();
	List<string> _keys = new List<string>();
	List<string> _gates = new List<string>();
	List<string> _values = new List<string>();
	List<Connection> _targets = new List<Connection>();
	List<SBInstance> _destinations = new List<SBInstance>();

	public SBValue Call( SBInstance instance, string name, List<SBValue> args )
	{
		var key = args[0].Text;
		if ( name == "hooks.send" )
		{
			if ( !instance.Program.Hooks.Contains( key ) || args[2].Text.Length > 256 || _keys.Count >= 64 ) return SBDataValue.Bool( false );
			var target = SBEvidence.Visible( instance.State, SBDataValue.Handle( args[1] ) );
			if ( target is null ) return SBDataValue.Bool( false );
			var route = key.Split( '/' );
			foreach ( var destination in instance.State.Modules.Scripts.Active )
			{
				if ( route[0] != destination.Program.Id + "@" + destination.Program.Version || !destination.Program.Exports.Contains( route[1] )
					|| !destination.ListensAfterRun( "hooks.request" ) || !instance.SpendSignal() ) continue;
				_sources.Add( instance );
				_gates.Add( instance.Gate );
				_keys.Add( route[1] );
				_values.Add( args[2].Text );
				_targets.Add( target );
				_destinations.Add( destination );
				return SBDataValue.Bool( true );
			}
			return SBDataValue.Bool( false );
		}
		if ( name == "hooks.read" )
		{
			if ( !instance.Program.Hooks.Contains( key ) ) throw new Exception( "Undeclared hook." );
			var parts = key.Split( '/' );
			foreach ( var source in instance.State.Modules.Scripts.Active )
			{
				if ( source.Failed || parts[0] != source.Program.Id + "@" + source.Program.Version ) continue;
				if ( source.Shared.ContainsKey( parts[1] ) ) return SBDataValue.Text( source.Shared[parts[1]] );
			}
			return SBDataValue.Text( "" );
		}
		if ( name != "hooks.emit" || !instance.Program.Exports.Contains( key ) ) throw new Exception( "Undeclared hook." );
		var value = args[1].Text;
		if ( value.Length > 1024 ) throw new Exception( "Hook payload limit reached." );
		if ( _keys.Count >= 64 || !instance.SpendSignal() ) return new SBValue( "nil", "" );
		_gates.Add( instance.Gate );
		instance.Shared[key] = value;
		_sources.Add( instance );
		_keys.Add( "hook:" + instance.Program.Id + "@" + instance.Program.Version + "/" + key );
		_values.Add( value );
		_targets.Add( null );
		_destinations.Add( null );
		return new SBValue( "nil", "" );
	}

	public void Flush( List<SBInstance> active )
	{
		if ( _keys.Count == 0 ) return;
		var n = Math.Min( 4, _keys.Count );
		for ( int i = 0; i < n; i++ )
		{
			if ( !_sources[i].Enabled( _gates[i] ) || !active.Contains( _sources[i] ) ) continue;
			var recipient = _destinations[i];
			if ( recipient is not null )
			{
				var id = SuperuserHostState.PlayerId( _targets[i] );
				if ( active.Contains( recipient ) && recipient.Listens( "hooks.request" ) && SBEvidence.Visible( recipient.State, id ) == _targets[i] )
				{
					var sender = _sources[i].Program;
					recipient.Observer( "hooks.request", new List<SBValue> { SBDataValue.Text( sender.Id + "@" + sender.Version ),
						new SBValue( "player", id ), SBDataValue.Text( _keys[i] ), SBDataValue.Text( _values[i] ) } );
				}
				continue;
			}
			foreach ( var module in active )
				if ( module.Listens( _keys[i] ) ) module.Event( _keys[i], new List<SBValue> { SBDataValue.Text( _values[i] ) } );
		}
		_sources.RemoveRange( 0, n );
		_gates.RemoveRange( 0, n );
		_keys.RemoveRange( 0, n );
		_values.RemoveRange( 0, n );
		_targets.RemoveRange( 0, n );
		_destinations.RemoveRange( 0, n );
	}

	public void Forget( string id )
	{
		for ( var i = _keys.Count - 1; i >= 0; i-- )
		{
			if ( _sources[i].Program.Id != id && _destinations[i]?.Program.Id != id ) continue;
			_sources.RemoveAt( i );
			_gates.RemoveAt( i );
			_keys.RemoveAt( i );
			_values.RemoveAt( i );
			_targets.RemoveAt( i );
			_destinations.RemoveAt( i );
		}
	}
}
