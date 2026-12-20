/// <summary>Discover native SignalOutput properties without a device or port allowlist. Breen exposes property
/// signatures through TypeLibrary, not arbitrary CLR types. Index additional live sources in the background so a
/// large scenery-only map doesn't slow the normal wiring, light and tracking passes.</summary>
public sealed class SuperuserPipPorts
{
	const int Page = 256;
	const int MaxTypes = 4096;
	Dictionary<string, List<string>> _ports = new Dictionary<string, List<string>>();
	List<Component> _collecting = new List<Component>();
	List<Component> _ready = new List<Component>();
	int _offset;
	float _next, _refresh;

	public List<string> Outputs( Component component )
	{
		var kind = component.ToString();
		if ( _ports.ContainsKey( kind ) ) return _ports[kind];
		var names = new List<string>();
		foreach ( var property in TypeLibrary.GetPropertyDescriptions( component, false ) )
		{
			var name = SuperuserPipPolicy.OutputName( property.ToString() );
			if ( name is not null && !names.Contains( name ) ) names.Add( name );
		}
		if ( _ports.Count < MaxTypes ) _ports[kind] = names;
		return names;
	}

	public void Discover( Scene scene )
	{
		if ( RealTime.Now < _next ) return;
		if ( _offset == 0 && RealTime.Now >= _refresh )
		{
			// A hotload can add a port to an already known type.
			_ports.Clear();
			_refresh = RealTime.Now + 15f;
		}
		var count = 0;
		foreach ( var part in scene.GetAllComponents<Component>().Skip( _offset ).Take( Page ) )
		{
			count++;
			// These four have dedicated fast scene indexes. Every type, including these, uses Outputs.
			if ( !part.IsValid() || part is ButtonEntity || part is SeatSignals || part is MotorEntity || part is LengthConstraintEntity ) continue;
			if ( Outputs( part ).Count > 0 ) _collecting.Add( part );
		}
		_offset += count;
		if ( count == Page ) return;
		_offset = 0;
		_next = RealTime.Now + 1f;
		var old = _ready;
		_ready = _collecting;
		_collecting = old;
		_collecting.Clear();
	}

	public IEnumerable<Component> Additional() => _ready;
}
