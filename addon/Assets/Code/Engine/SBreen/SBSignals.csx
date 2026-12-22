/// <summary>One bounded queue per host. Flush after command dispatch so listeners never borrow caller authority.</summary>
public sealed class SBSignals
{
	List<SBInstance> _sources = new List<SBInstance>();
	List<string> _keys = new List<string>();
	List<string> _gates = new List<string>();
	List<string> _values = new List<string>();
	List<Connection> _targets = new List<Connection>();
	List<SBInstance> _destinations = new List<SBInstance>();

	// Events of external addons, which are no sBreen instance
	List<SBProgram> _addons = new List<SBProgram>();
	List<string> _addonKeys = new List<string>();
	List<string> _addonValues = new List<string>();

	const int MostText = 1024;
	const int MostDepth = 4;
	// All module calls started by one handler run, at every level, share this much work.
	const int MostWork = 10000;
	const int CallWork = 100;
	SBInstance _root;
	int _rootRun;
	int _work;
	int _depth;
	string _topic = "";
	string _answer;

	static SBInstance Provider( SBInstance instance, string reference )
	{
		if ( !instance.Program.Hooks.Contains( reference ) ) throw new Exception( "Undeclared module call." );
		var route = reference.Split( '/' );
		foreach ( var module in instance.State.Modules.Scripts.Active )
			if ( module != instance && !module.Failed && SBHooks.Names( route[0], module.Program ) && module.Program.Exports.Contains( route[1] ) ) return module;
		return null;
	}

	// The provider runs in its own frame with its own budgets. A module already on the stack does not listen, so a cycle ends.
	// One budget for every handler that answers this call.
	SBVm Budget( SBInstance instance )
	{
		if ( _depth == 0 && (_root != instance || _rootRun != instance.Runs) )
		{
			_root = instance;
			_rootRun = instance.Runs;
			_work = 0;
		}
		_work += CallWork;
		if ( _work >= MostWork ) throw instance.Over( "Module calls did too much work in one handler." );
		var budget = new SBVm();
		budget.Seed = instance.Stack + 8;
		budget.Limit( MostWork - _work );
		return budget;
	}

	/// <summary>An external addon's event, sent with the next flush. False when too many wait or the text is too long.</summary>
	public bool Raise( SBProgram addon, string key, string value )
	{
		if ( _addons.Count >= 64 || value.Length > MostText ) return false;
		_addons.Add( addon );
		_addonKeys.Add( key );
		_addonValues.Add( value );
		return true;
	}

	void FlushAddons( List<SBInstance> active )
	{
		if ( _addons.Count == 0 ) return;
		var addons = _addons;
		var keys = _addonKeys;
		var values = _addonValues;
		_addons = new List<SBProgram>();
		_addonKeys = new List<string>();
		_addonValues = new List<string>();
		for ( int i = 0; i < addons.Count; i++ )
			foreach ( var module in active )
			{
				var name = SBHooks.Listener( module.Program, addons[i], keys[i] );
				if ( name is not null && module.Listens( name ) ) module.Event( name, new List<SBValue> { SBDataValue.Text( values[i] ) } );
			}
	}

	// The external addon that offers what this module imported and is asking for; "" when none runs
	static string Addon( SBInstance instance, string reference )
	{
		if ( !instance.Program.Hooks.Contains( reference ) ) return "";
		var route = reference.Split( '/' );
		var modules = instance.State.Modules;
		var id = route[0].Split( '@' )[0];
		var program = modules.Addons.Program( id );
		return program is not null && SBHooks.Names( route[0], program ) && modules.Addons.HasFunction( id, route[1] ) ? id : "";
	}

	SBValue AskAddon( SBInstance instance, string addon, string name, List<SBValue> args )
	{
		if ( name == "exports.has" ) return SBDataValue.Bool( true );
		var about = name == "exports.callFor";
		var data = args[about ? 2 : 1].Text;
		if ( data.Length > MostText ) throw new Exception( "A module call holds at most 1024 characters." );
		var player = about ? SBDataValue.Handle( args[1] ) : "";
		if ( about && SBEvidence.Visible( instance.State, player ) is null ) return SBDataValue.Text( "" );
		// The same work limit as a call to another module, so a loop of calls ends
		Budget( instance );
		var answer = instance.State.Modules.Function( addon, args[0].Text.Split( '/' )[1], player, data ) ?? "";
		return SBDataValue.Text( SBChatText.Clean( answer, MostText ) );
	}

	SBValue Ask( SBInstance instance, string name, List<SBValue> args )
	{
		var reference = args[0].Text;
		var addon = Addon( instance, reference );
		if ( addon != "" ) return AskAddon( instance, addon, name, args );
		var provider = Provider( instance, reference );
		if ( name == "exports.has" ) return SBDataValue.Bool( provider is not null );
		var about = name == "exports.callFor";
		var data = args[about ? 2 : 1].Text;
		if ( data.Length > MostText ) throw new Exception( "A module call holds at most 1024 characters." );
		var wanted = about ? "exports.requestFor" : "exports.request";
		if ( provider is null || _depth >= MostDepth || !provider.Listens( wanted ) ) return SBDataValue.Text( "" );
		var topic = reference.Split( '/' )[1];
		var sender = SBDataValue.Text( instance.Program.Id + "@" + instance.Program.Version );
		var values = new List<SBValue> { sender };
		if ( about )
		{
			var id = SBDataValue.Handle( args[1] );
			if ( SBEvidence.Visible( instance.State, id ) is null ) return SBDataValue.Text( "" );
			values.Add( new SBValue( "player", id ) );
		}
		values.Add( SBDataValue.Text( topic ) );
		values.Add( SBDataValue.Text( data ) );
		var budget = Budget( instance );
		var used = budget.Used;
		var topicBefore = _topic;
		var answerBefore = _answer;
		_topic = topic;
		_answer = null;
		_depth++;
		try
		{
			provider.Observer( wanted, values, null, budget );
			return SBDataValue.Text( _answer ?? "" );
		}
		finally
		{
			_depth--;
			_work += budget.Used - used;
			_topic = topicBefore;
			_answer = answerBefore;
		}
	}

	SBValue Answer( SBInstance instance, List<SBValue> args )
	{
		if ( _depth == 0 || !instance.EventName.StartsWith( "exports.request" ) ) throw new Exception( "Answer only while handling a module call." );
		if ( args[1].Text.Length > MostText ) throw new Exception( "A module answer holds at most 1024 characters." );
		if ( args[0].Text == _topic ) _answer ??= args[1].Text;
		return new SBValue( "nil", "" );
	}

	public SBValue Call( SBInstance instance, string name, List<SBValue> args )
	{
		if ( name == "exports.answer" ) return Answer( instance, args );
		if ( name.StartsWith( "exports." ) ) return Ask( instance, name, args );
		var key = args[0].Text;
		if ( name == "hooks.send" )
		{
			if ( !instance.Program.Hooks.Contains( key ) || args[2].Text.Length > 256 || _keys.Count >= 64 ) return SBDataValue.Bool( false );
			var target = SBEvidence.Visible( instance.State, SBDataValue.Handle( args[1] ) );
			if ( target is null ) return SBDataValue.Bool( false );
			var route = key.Split( '/' );
			foreach ( var destination in instance.State.Modules.Scripts.Active )
			{
				if ( !SBHooks.Names( route[0], destination.Program ) || !destination.Program.Exports.Contains( route[1] )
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
				if ( source.Failed || !SBHooks.Names( parts[0], source.Program ) ) continue;
				if ( source.Shared.ContainsKey( parts[1] ) ) return SBDataValue.Text( source.Shared[parts[1]] );
			}
			var id = parts[0].Split( '@' )[0];
			var addon = instance.State.Modules.Addons.Program( id );
			return SBDataValue.Text( addon is not null && SBHooks.Names( parts[0], addon ) ? instance.State.Modules.Addons.Shared( id, parts[1] ) : "" );
		}
		if ( name != "hooks.emit" || !instance.Program.Exports.Contains( key ) ) throw new Exception( "Undeclared hook." );
		var value = args[1].Text;
		if ( value.Length > 1024 ) throw new Exception( "Hook payload limit reached." );
		if ( _keys.Count >= 64 || !instance.SpendSignal() ) return new SBValue( "nil", "" );
		_gates.Add( instance.Gate );
		instance.Shared[key] = value;
		_sources.Add( instance );
		_keys.Add( key );
		_values.Add( value );
		_targets.Add( null );
		_destinations.Add( null );
		return new SBValue( "nil", "" );
	}

	public void Flush( List<SBInstance> active )
	{
		FlushAddons( active );
		if ( _keys.Count == 0 ) return;
		var n = 0;
		var end = _keys.Count;
		var remaining = SBEventBudget.BatchSteps;
		while ( SBEventBudget.More( n, end, remaining ) )
		{
			var i = n++;
			if ( !_sources[i].Enabled( _gates[i] ) || !active.Contains( _sources[i] ) ) continue;
			var recipient = _destinations[i];
			if ( recipient is not null )
			{
				remaining -= Deliver( i, active, recipient );
				continue;
			}
			foreach ( var module in active )
			{
				var name = SBHooks.Listener( module.Program, _sources[i].Program, _keys[i] );
				if ( name is not null && module.Listens( name ) ) module.Event( name, new List<SBValue> { SBDataValue.Text( _values[i] ) } );
			}
		}
		_sources.RemoveRange( 0, n );
		_gates.RemoveRange( 0, n );
		_keys.RemoveRange( 0, n );
		_values.RemoveRange( 0, n );
		_targets.RemoveRange( 0, n );
		_destinations.RemoveRange( 0, n );
	}

	// Keep published handlers independent, but count all their work against the next queued request.
	int Deliver( int i, List<SBInstance> active, SBInstance recipient )
	{
		var id = SuperuserHostState.PlayerId( _targets[i] );
		if ( !active.Contains( recipient ) || !recipient.Listens( "hooks.request" ) || SBEvidence.Visible( recipient.State, id ) != _targets[i] ) return 0;
		var sender = _sources[i].Program;
		var args = new List<SBValue> { SBDataValue.Text( sender.Id + "@" + sender.Version ),
			new SBValue( "player", id ), SBDataValue.Text( _keys[i] ), SBDataValue.Text( _values[i] ) };
		var before = recipient.Steps;
		recipient.Observer( "hooks.request", args );
		return SBEventBudget.Cost( before, recipient.Steps );
	}

	// By instance: withdrawing a candidate release must not drop what the running release has queued.
	public void Forget( SBInstance instance )
	{
		if ( _root == instance ) _root = null;
		for ( var i = _keys.Count - 1; i >= 0; i-- )
		{
			if ( _sources[i] != instance && _destinations[i] != instance ) continue;
			_sources.RemoveAt( i );
			_gates.RemoveAt( i );
			_keys.RemoveAt( i );
			_values.RemoveAt( i );
			_targets.RemoveAt( i );
			_destinations.RemoveAt( i );
		}
	}
}
