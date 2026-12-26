/// <summary>Private to one script instance. No script identifiers, player handles or mutable lists cross into another VM.</summary>
public sealed class SBRuleBinding
{
	SBInstance _instance;
	List<string> _effects = new List<string>();
	List<List<SBValue>> _arguments = new List<List<SBValue>>();
	Dictionary<string, SuperuserPropSafety> _rates = new Dictionary<string, SuperuserPropSafety>();
	Dictionary<string, List<string>> _parsed = new Dictionary<string, List<string>>();
	SBPropDecision _result;
	string _actor;
	string _phase;
	public SBFrameLoad Load;
	public List<string> Declared = new List<string>();
	public string Diagnostics = "";

	public SBRuleBinding( SBInstance instance ) => _instance = instance;

	public static bool Hook( string name ) => name.StartsWith( "props." ) || name == "wire.input" || name == "world.light" || name == "world.tracking";

	public void Configure()
	{
		_effects.Clear();
		_arguments.Clear();
		Load = null;
		if ( _instance.Listens( "props.configure" ) ) _instance.Event( "props.configure", new List<SBValue>() );
	}

	public void Apply( SBPropPolicy policy )
	{
		for ( int i = 0; i < _effects.Count; i++ ) policy.Apply( _effects[i], _arguments[i] );
	}

	public void Decide( string name, string actor, string phase, List<SBValue> args, SBPropDecision result )
	{
		_result = result;
		_actor = actor;
		_phase = phase;
		try { _instance.Event( name, args ); }
		finally { _result = null; _actor = null; _phase = null; }
	}

	bool Matches( string field, string value, string mode )
	{
		var state = _instance.State;
		var key = _instance.Program.Id + "." + field;
		var registry = state.Settings.Registry;
		var definition = registry.Definition( key );
		if ( definition is null || definition.Module != _instance.Program.Id || definition.Kind != "list" ) throw new Exception( "Expected a list in this module." );
		var ranks = string.IsNullOrEmpty( _actor ) || state.Resolver is null ? null : state.Resolver.SettingRanks( _actor );
		var text = registry.ValueFor( key, ranks ) ?? "";
		if ( text == "" ) return false;
		if ( !_parsed.ContainsKey( text ) )
		{
			if ( _parsed.Count >= 64 ) _parsed.Clear();
			_parsed[text] = SuperuserPropProtectionBlocklist.Parse( text );
		}
		var items = _parsed[text];
		switch ( mode )
		{
			case "exact": return items.Contains( SuperuserPropProtectionBlocklist.Path( value ) );
			case "path": return SuperuserPropProtectionBlocklist.Blocks( items, value );
			case "prefab": return SuperuserPropProtectionBlocklist.BlocksPrefab( items, value );
			case "tool": return SuperuserPropProtectionBlocklist.BlocksTool( items, value );
			case "exempt": return SuperuserPropProtectionBlocklist.ExemptsTool( items, value );
			default: throw new Exception( "Unknown matcher." );
		}
	}

	static int Integer( SBValue arg, int maximum )
	{
		var n = SuperuserArgumentParser.ReadInteger( arg.Text );
		if ( n < 0 || n > maximum ) throw new Exception( "Expected 0 to " + maximum + "." );
		return (int)n;
	}

	public SBValue Call( string scope, string name, List<SBValue> args )
	{
		if ( scope == "props.presets" )
		{
			var key = args[0].Text;
			if ( name == "presets.set" ) Superuser.SettingPreset( key, _instance.Program.Id + "." + args[1].Text, args[2].Text );
			else if ( name == "permission.declare" && key.StartsWith( _instance.Program.Id + "." ) )
			{
				var rank = args[3].Text;
				if ( (key == SBPropContract.Owner || key == SBPropContract.Clean) && rank == "player"
					|| key == SBPropContract.Bypass && rank != "" && rank != "admin" ) throw new Exception( "Unsafe permission default." );
				Superuser.Permission( key, args[1].Text, args[2].Text, rank, _instance.Program.Title );
				Declared.Add( key );
			}
			else if ( name == "ownership.diagnostics" && key.StartsWith( _instance.Program.Id + "." ) ) Diagnostics = key;
			else throw new Exception( "Unknown declaration." );
			return null;
		}
		if ( scope == "props.configure" )
		{
			if ( name == "performance.sample" )
			{
				var percent = Integer( args[0], 500 );
				var frames = Integer( args[1], 120 );
				if ( frames < 1 ) throw new Exception( "Specify 1 to 120 frames." );
				if ( percent > 0 ) Load = new SBFrameLoad( SBFrameLoad.Noticeable, 1, percent, frames );
			}
			else if ( name == "performance.lag" )
			{
				var slowest = Integer( args[0], 1000 );
				var seconds = SuperuserArgumentParser.ReadNumber( args[1].Text );
				if ( slowest < 34 || !(seconds >= 1 && seconds <= 60) ) throw new Exception( "Expected 34 to 1000 milliseconds for 1 to 60 seconds." );
				Load = new SBFrameLoad( slowest, seconds, 0, 3 );
			}
			else
			{
				if ( _effects.Count >= 64 ) throw new Exception( "Too many physics subscriptions." );
				_effects.Add( name );
				_arguments.Add( args );
			}
			return null;
		}
		if ( _result is null ) throw new Exception( "A live decision is required." );
		if ( name == "rule.deny" ) _result.Deny( SBChatText.Clean( args[0].Text, 180 ) );
		else if ( name == "rule.clamp" && scope == "world.light" ) _result.Clamp( SuperuserArgumentParser.ReadNumber( args[0].Text ) );
		else if ( name == "rule.matches" ) return SBDataValue.Bool( Matches( args[0].Text, args[1].Text, args[2].Text ) );
		else if ( name == "rule.admit" && (scope == "props.tool" || scope == "props.batch") )
		{
			var count = Integer( args[0], 65536 );
			var limit = Integer( args[1], 1024 );
			var seconds = SuperuserArgumentParser.ReadNumber( args[2].Text );
			if ( !(seconds >= 0.1 && seconds <= 10) ) throw new Exception( "Expected a rate window of 0.1 to 10 seconds." );
			var key = scope + _phase;
			if ( !_rates.ContainsKey( key ) ) _rates[key] = new SuperuserPropSafety();
			return SBDataValue.Bool( _rates[key].Admit( _actor, RealTime.Now, count, limit, (float)seconds ) );
		}
		else throw new Exception( "Unavailable rule operation." );
		return null;
	}
}
