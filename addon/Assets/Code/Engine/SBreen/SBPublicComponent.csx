/// <summary>Inspect metadata first. Never serialize an entire component just to find a public scalar.</summary>
public sealed class SBPublicComponent
{
	Component _source;
	int _version;
	Dictionary<string, string> _fields;

	public void Sample( Component source, SBPublicSamples samples, SBPublicRow row )
	{
		var approved = samples.Approved;
		if ( _source != source || samples.ApprovalVersion != _version )
		{
			_source = source;
			_version = samples.ApprovalVersion;
			_fields?.Clear();
			var name = source.ToString();
			if ( !SBPublicPolicy.Safe( name ) ) return;
			var count = 0;
			foreach ( var property in TypeLibrary.GetPropertyDescriptions( source, false ) )
			{
				if ( ++count > 80 ) break;
				var field = SBPublicPolicy.Scalar( property.ToString() );
				if ( field is null ) continue;
				var path = name + "." + field;
				if ( !approved.ContainsKey( path ) || approved[path] is null ) continue;
				_fields ??= new Dictionary<string, string>();
				_fields[field] = path;
			}
		}
		if ( _fields is null ) return;
		foreach ( var field in _fields.Keys )
		{
			var path = _fields[field];
			var alias = SBPublicRow.Alias( field );
			var shortName = alias != "" && samples.Aliases[alias] == path && samples.Keys.Has( alias ) && !row.Has( alias );
			var named = samples.Keys.Has( path ) && !row.Values.ContainsKey( path );
			if ( !named && !shortName ) continue;
			var current = TypeLibrary.GetPropertyValue( source, field );
			var value = SBMenuProperty.Scalar( current );
			if ( value is null ) continue;
			var gate = approved[path];
			if ( named ) row.Set( path, value, gate );
			if ( shortName && current is not bool && (alias == "team" || alias == "weapon" || current is not string) ) row.Set( alias, value, gate );
		}
	}
}
