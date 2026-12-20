/// <summary>Only deltas. A draft initially shares immutable per-item rows and replaces the ones edited.</summary>
public sealed class SBStatProfile
{
	public Dictionary<string, Dictionary<string, string>> Changes = new Dictionary<string, Dictionary<string, string>>();

	public SBStatProfile Copy()
	{
		var result = new SBStatProfile();
		foreach ( var id in Changes.Keys ) result.Changes.Add( id, Changes[id] );
		return result;
	}

	public string Value( string id, SBStatField field ) => Changes.ContainsKey( id ) && Changes[id].ContainsKey( field.Id ) ? Changes[id][field.Id] : field.Default;

	public void Patch( SBStatItem item, Dictionary<string, string> values )
	{
		var row = new Dictionary<string, string>();
		if ( Changes.ContainsKey( item.Id ) )
			foreach ( var key in Changes[item.Id].Keys ) row.Add( key, Changes[item.Id][key] );
		foreach ( var key in values.Keys )
		{
			var field = item.Field( key );
			if ( field is null ) throw new Exception( "Unknown stat on " + item.Name + ". Refresh the catalog." );
			var value = field.Normalize( values[key] );
			if ( value == field.Default ) row.Remove( key );
			else row[key] = value;
		}
		if ( row.Count == 0 ) Changes.Remove( item.Id );
		else Changes[item.Id] = row;
	}

	public void Scale( SBStatProfile basis, List<SBStatItem> items, string category, string keys, double percent )
	{
		var selected = keys.Split( ',' );
		var any = false;
		foreach ( var item in items )
		{
			if ( category != "" && item.Category != category ) continue;
			Dictionary<string, string> values = null;
			foreach ( var field in item.Fields )
			{
				if ( (field.Kind != "number" && field.Kind != "integer") || !selected.Contains( field.Key ) ) continue;
				var original = basis.Value( item.Id, field );
				var value = field.Scale( percent, original );
				if ( value is null ) throw new Exception( item.Name + ": " + field.Label + " would be out of range." );
				if ( value == original ) continue;
				values ??= new Dictionary<string, string>();
				values.Add( field.Id, value );
			}
			if ( values is null ) continue;
			Patch( item, values );
			any = true;
		}
		if ( !any ) throw new Exception( "No matching values would change." );
	}
}
