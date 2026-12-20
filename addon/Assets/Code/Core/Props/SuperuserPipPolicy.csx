/// <summary>Policy for a host audit of the live Sandbox wiring graph, not a record of who clicked a port.
/// Counts last one pass, including its continuation frames; removing a wire frees its share on the next pass.</summary>
public sealed class SuperuserPipPolicy
{
	public const string Guard = "moderation.pip_guard";
	public const string Protect = "moderation.pip_protect";
	public const string CrossOwner = "moderation.pip_cross_owner";
	public const string Wires = "moderation.pip_wires";
	public const string Fanout = "moderation.pip_fanout";
	public const string Nodes = "moderation.pip_nodes";
	public const string Delay = "moderation.pip_delay";
	public const string DelayBudget = "moderation.pip_delay_budget";
	const string Group = "Sandbox: PiP wiring";

	public static void Declare( SuperuserSettingRegistry registry, SuperuserSettingsFiles files )
	{
		var shared = SuperuserSettingDefinition.SharedSection;
		var definitions = new List<SuperuserSettingDefinition>
		{
			new SuperuserSettingDefinition( "moderation", Guard, "bool", "true", 0, 0, "", Group, shared, "Protect PiP wiring",
				"Periodically disconnect unsafe player wiring, including pasted builds. A signal can arrive before the scan. Map-only circuits are left alone. Additional prop rules still apply when off.", false ),
			new SuperuserSettingDefinition( "moderation", Protect, "bool", "true", 0, 0, "", Group, shared, "Protect owned receivers",
				"Require the source owner to own the receiver, have tool access through Prop Protection, or have moderation.pip_cross_owner and pass immunity. Unclaimed sources cannot drive owned devices. Native Sandbox access still applies.", false ),
			Limit( Wires, "256", 4096, "Wires per player", "Maximum live connections from one player's devices. Zero disconnects all player wiring." ),
			Limit( Fanout, "64", 512, "Wires per output", "Maximum destinations of one output, including component links." ),
			Limit( Nodes, "8", 32, "MidPips per wire", "Maximum inline modifiers on one wire, including inverters, delays and add-on types. Zero allows direct wires only." ),
			Limit( Delay, "60", 600, "Delay per wire (seconds)", "Maximum combined native Delay time on one wire. Zero allows no waiting." ),
			Limit( DelayBudget, "300", 3600, "Delay per player (seconds)", "Maximum combined native Delay time across the player's wires. This limits delayed wiring, not the number of events already queued." )
		};
		foreach ( var definition in definitions ) registry.Declare( definition.ForOwners(), files );
	}

	static SuperuserSettingDefinition Limit( string key, string initial, int maximum, string title, string help ) =>
		new SuperuserSettingDefinition( "moderation", key, "integer", initial, 0, maximum, "", Group, SuperuserSettingDefinition.SharedSection, title, help, true );

	Dictionary<string, int> _wires = new Dictionary<string, int>();
	Dictionary<string, int> _outputs = new Dictionary<string, int>();
	Dictionary<string, double> _delay = new Dictionary<string, double>();
	HashSet<string> _counted = new HashSet<string>();
	HashSet<Guid> _ids = new HashSet<Guid>();
	int _maxWires, _maxOutput, _maxNodes;
	double _maxDelay, _maxTotal;
	float _position;
	double _seconds;
	public bool Active { get; private set; }
	public bool ProtectOwners { get; private set; }

	// Only the Sandbox adapter declares these settings. A saved value from another game isn't a declaration.
	public static bool Enabled( SuperuserSettingRegistry registry ) => registry.Definition( Guard ) is not null && registry.Value( Guard ) == "true";

	public void Begin( SuperuserSettingRegistry registry )
	{
		_wires.Clear();
		_outputs.Clear();
		_delay.Clear();
		_counted.Clear();
		Active = Enabled( registry );
		ProtectOwners = Active && registry.Value( Protect ) == "true";
		if ( !Active ) return;
		_maxWires = (int)registry.Number( Wires );
		_maxOutput = (int)registry.Number( Fanout );
		_maxNodes = (int)registry.Number( Nodes );
		_maxDelay = registry.Number( Delay );
		_maxTotal = registry.Number( DelayBudget );
	}

	public bool MayDrive( string source, string target, bool authorized ) => !ProtectOwners || target is null || source == target
		|| (source is not null && authorized);

	public bool Counted( string route ) => _counted.Contains( route );

	public static bool Port( string id ) => id is not null && id.Length <= 128 && !string.IsNullOrWhiteSpace( id ) && !id.Contains( ':' );

	// A signature, never an arbitrary member name supplied by a link. Match the exact public native port type.
	public static string OutputName( string signature )
	{
		const string prefix = "SignalOutput ";
		if ( signature is null || !signature.StartsWith( prefix ) ) return null;
		var name = signature.Substring( prefix.Length );
		return Port( name ) && !name.Contains( '.' ) && !name.Contains( ' ' ) ? name : null;
	}

	public bool StartWire( int count )
	{
		_ids.Clear();
		_position = 0f;
		_seconds = 0;
		return !Active || count <= _maxNodes;
	}

	// Don't run Process: it is game code and can have side effects. Unknown modifiers share the structural limits.
	public bool Node( Guid id, float position, float seconds )
	{
		if ( !Active ) return true;
		if ( id == Guid.Empty || !(position > _position && position < 1f) || !(seconds >= 0f && seconds <= 60f) || !_ids.Add( id ) ) return false;
		_position = position;
		_seconds += seconds;
		return _seconds <= _maxDelay;
	}

	// A page boundary can move while components are removed. Re-visiting a route must not charge it twice.
	public bool Admit( string owner, string output, string route )
	{
		if ( !Active || owner is null || _counted.Contains( route ) ) return true;
		var count = _wires.ContainsKey( owner ) ? _wires[owner] : 0;
		var destinations = _outputs.ContainsKey( output ) ? _outputs[output] : 0;
		var total = _delay.ContainsKey( owner ) ? _delay[owner] : 0.0;
		if ( count >= _maxWires || destinations >= _maxOutput || total + _seconds > _maxTotal ) return false;
		_counted.Add( route );
		_wires[owner] = count + 1;
		_outputs[output] = destinations + 1;
		_delay[owner] = total + _seconds;
		return true;
	}
}
