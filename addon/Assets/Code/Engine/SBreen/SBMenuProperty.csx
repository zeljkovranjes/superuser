/// <summary>Quarter-second snapshots shared across modules. Read only approved direct properties, never an inventory graph.
/// Serialization is used for inventory discovery and the initial list of public scalar names, not for refreshes.</summary>
public sealed class SBMenuProperty
{
	public GameObject Body;
	Dictionary<string, double> _until = new Dictionary<string, double>();
	Dictionary<string, string> _fields = new Dictionary<string, string>();
	Dictionary<string, HashSet<string>> _public = new Dictionary<string, HashSet<string>>();

	public static SBValue Read( SBInstance script, List<SBValue> args )
	{
		var component = args[1].Text;
		var field = args[2].Text;
		var path = component + "." + field;
		if ( !SuperuserHost.IsHostMachine() || !SBMenuField.Allowed( component ) || !SBMenuField.Allowed( field )
			|| !script.Program.Capabilities.Contains( "game.property:" + path ) ) return SBDataValue.Text( "" );
		var owner = SBMotion.Resolve( script, args[0] );
		var host = SuperuserHost.Find( Game.ActiveScene );
		if ( owner is null || host is null || host.State != script.State || !script.State.IsReady ) return SBDataValue.Text( "" );
		var body = host.Adapter is null ? SBHudGeneric.Body( host.Scene, owner ) : host.Adapter.Body( owner );
		if ( !body.IsValid() || body.IsDestroyed || !body.Active || body.Scene != host.Scene || body.Network.Owner != owner ) return SBDataValue.Text( "" );
		var service = SBHub.Ensure( host ).Menus;
		var cache = service.Properties;
		if ( !cache.ContainsKey( owner.Id ) )
		{
			if ( cache.Count >= SuperuserArgumentParser.MaximumOnlinePlayers ) return SBDataValue.Text( "" );
			cache[owner.Id] = new SBMenuProperty();
		}
		var snapshot = cache[owner.Id];
		if ( snapshot.Body != body )
		{
			snapshot.Body = body;
			snapshot._fields.Clear();
			snapshot._public.Clear();
			snapshot._until.Clear();
		}
		if ( !snapshot._until.ContainsKey( component ) || snapshot._until[component] <= RealTime.NowDouble )
		{
			if ( !service.Reads.Allow( RealTime.NowDouble ) ) return SBDataValue.Text( snapshot._fields.ContainsKey( path ) ? snapshot._fields[path] : "" );
			snapshot.Sample( script.State, component );
		}
		if ( snapshot._fields.ContainsKey( path ) ) return SBDataValue.Text( snapshot._fields[path] );
		var key = script.Program.Id + ":" + path;
		if ( service.MissingProperties.Count < 256 && service.MissingProperties.Add( key ) )
			script.State.Modules.Scripts.Print( script.Program.Id, path + " is not available in this game." );
		return SBDataValue.Text( "" );
	}

	public static void Discover( Scene scene, SBMenuInventory inventory )
	{
		var host = SuperuserHost.Find( scene );
		var body = host?.Adapter is null ? SBHudGeneric.Body( scene, Connection.Local ) : host.Adapter.Body( Connection.Local );
		if ( !body.IsValid() || body.IsDestroyed || !body.Active || body.Network.Owner != Connection.Local ) return;
		foreach ( var component in body.Components.GetAll<Component>( FindMode.Enabled | FindMode.InSelf ).Take( 24 ) )
		{
			var name = component.ToString();
			if ( !SBMenuField.Allowed( name ) ) continue;
			foreach ( var field in Public( component, name ) ) inventory.Add( name + "." + field );
		}
	}

	static HashSet<string> Public( Component component, string name )
	{
		var result = new HashSet<string>();
		var data = component.Serialize() as JsonObject;
		if ( data is null || data["__type"] is null || data["__type"].GetValue<string>() != name ) return result;
		var checkedFields = 0;
		foreach ( var pair in data )
		{
			if ( ++checkedFields > 80 ) break;
			if ( pair.Key != "Flags" && SBMenuField.Allowed( pair.Key ) && SBMenuField.Scalar( pair.Value ) is not null ) result.Add( pair.Key );
		}
		return result;
	}

	void Sample( SuperuserHostState state, string name )
	{
		if ( !_until.ContainsKey( name ) && _until.Count >= 32 ) return;
		_until[name] = RealTime.NowDouble + 0.25;
		Component source = null;
		foreach ( var item in Body.Components.GetAll<Component>( FindMode.Enabled | FindMode.InSelf ).Take( 24 ) )
		{
			if ( item.Active && item.ToString() == name ) { source = item; break; }
		}
		if ( source is not null && !_public.ContainsKey( name ) ) _public[name] = Public( source, name );
		var prefix = "game.property:" + name + ".";
		foreach ( var script in state.Modules.Scripts.Active )
		{
			if ( !script.Enabled( "" ) ) continue;
			foreach ( var cap in script.Program.Capabilities )
			{
				if ( !cap.StartsWith( prefix ) ) continue;
				var field = cap.Substring( prefix.Length );
				var key = name + "." + field;
				_fields.Remove( key );
				if ( source is null || !_public[name].Contains( field ) || _fields.Count >= 256 ) continue;
				var current = TypeLibrary.GetPropertyValue( source, field );
				if ( current is null ) continue;
				string value = null;
				if ( current is bool flag ) value = flag ? "true" : "false";
				else if ( current is string text ) value = SBMenuField.Scalar( JsonValue.Create( text ) );
				else if ( current is int || current is long || current is float || current is double || current is short || current is byte || current is uint )
				{
					var raw = current.ToString();
					if ( SuperuserArgumentParser.IsNumber( raw ) && Math.Abs( SuperuserArgumentParser.ReadNumber( raw ) ) <= 1000000000.0 ) value = raw;
				}
				else if ( current is Enum ) value = SBMenuField.Scalar( JsonValue.Create( current.ToString() ) );
				if ( value is not null ) _fields[key] = value;
			}
		}
	}
}
