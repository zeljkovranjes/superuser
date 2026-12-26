/// <summary>Immutable subscription index for one applied settings revision.</summary>
public sealed class SuperuserPropProtectionSettings : SBPropPolicy
{
	Dictionary<string, List<SBInstance>> _listeners = new Dictionary<string, List<SBInstance>>();
	List<SBFrameLoad> _samplers = new List<SBFrameLoad>();
	public bool Lagging { get; private set; }

	public SuperuserPropProtectionSettings( List<SBInstance> users )
	{
		foreach ( var module in users )
		{
			module.Binding.Apply( this );
			if ( module.Binding.Load is not null ) _samplers.Add( module.Binding.Load );
			foreach ( var handler in module.Program.Events )
			{
				var key = handler.Name;
				if ( !SBRuleBinding.Hook( key ) ) continue;
				if ( !_listeners.ContainsKey( key ) ) _listeners[key] = new List<SBInstance>();
				var row = _listeners[key];
				if ( row.Contains( module ) ) continue;
				var priority = module.Rules( key )[0].Priority;
				var index = 0;
				while ( index < row.Count && row[index].Rules( key )[0].Priority >= priority ) index++;
				row.Insert( index, module );
			}
		}
	}

	public void SampleLoad( double now )
	{
		Lagging = false;
		foreach ( var sample in _samplers )
		{
			sample.SampleLoad( now );
			if ( sample.Lagging ) Lagging = true;
		}
	}

	public bool Listening( string name ) => _listeners.ContainsKey( name );

	public SBPropDecision Decide( string name, string actor, string phase, List<SBValue> args )
	{
		var result = new SBPropDecision();
		if ( !_listeners.ContainsKey( name ) ) return result;
		foreach ( var module in _listeners[name] )
		{
			if ( !module.Listens( name ) ) continue;
			module.Binding.Decide( name, actor, phase, args, result );
			if ( result.Denied && name != "world.light" ) break;
		}
		return result;
	}
}
