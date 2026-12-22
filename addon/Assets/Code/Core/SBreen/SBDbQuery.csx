/// <summary>Indexes are built only when queried, shared until the next table edit, and never saved.</summary>
public sealed class SBDbQuery
{
	SBDataBook _book;
	Dictionary<string, Dictionary<string, List<string>>> _indices = new Dictionary<string, Dictionary<string, List<string>>>();
	Dictionary<string, List<string>> _ranked = new Dictionary<string, List<string>>();

	public SBDbQuery( SBDataBook book ) { _book = book; }

	static long Integer( SBValue value ) => SuperuserArgumentParser.ReadInteger( SBDataField.Scalar( "int", value ).Text );

	static SBValue At( List<string> ids, long index ) => new SBValue( "int", index < 0 || index >= ids.Count ? "0" : ids[(int)index] );

	public SBValue Call( string name, List<SBValue> args )
	{
		if ( name == "db.id" ) return At( _book.Ids, Integer( args[1] ) );
		var field = _book.Field( args[1].Text );
		if ( name == "db.top" ) return At( Ranked( field ), args.Count > 2 ? Integer( args[2] ) : 0L );
		var value = SBDataField.Scalar( field.Kind, args[2] ).Text;
		var after = name == "db.next" ? Integer( args[3] ) : 0L;
		var ids = _book.Ids;
		if ( field.Indexed )
		{
			if ( !_indices.ContainsKey( field.Name ) ) Build( field );
			var index = _indices[field.Name];
			if ( !index.ContainsKey( value ) ) return SBDataValue.Int( 0 );
			ids = index[value];
		}
		var low = 0;
		var high = ids.Count;
		while ( low < high )
		{
			var mid = (low + high) / 2;
			if ( SuperuserArgumentParser.ReadInteger( ids[mid] ) <= after ) low = mid + 1;
			else high = mid;
		}
		if ( !field.Indexed )
			while ( low < ids.Count && _book.Get( ids[low], field ).Text != value ) low++;
		return At( ids, low );
	}

	void Build( SBDataField field )
	{
		var buckets = new Dictionary<string, List<string>>();
		foreach ( var id in _book.Ids )
		{
			var value = _book.Get( id, field ).Text;
			if ( !buckets.ContainsKey( value ) ) buckets[value] = new List<string>();
			buckets[value].Add( id );
		}
		_indices.Add( field.Name, buckets );
	}

	List<string> Ranked( SBDataField field )
	{
		if ( _ranked.ContainsKey( field.Name ) ) return _ranked[field.Name];
		var ids = new List<string>( _book.Ids );
		var numeric = field.Kind == "int" || field.Kind == "number";
		var numbers = new Dictionary<string, double>();
		var texts = new Dictionary<string, string>();
		foreach ( var id in ids )
		{
			var text = _book.Get( id, field ).Text;
			if ( numeric ) numbers[id] = SuperuserArgumentParser.ReadNumber( text );
			else texts[id] = text;
		}
		ids.Sort( ( a, b ) =>
		{
			var order = numeric ? numbers[b].CompareTo( numbers[a] ) : string.CompareOrdinal( texts[b], texts[a] );
			if ( order != 0 ) return order;
			return a.Length != b.Length ? a.Length - b.Length : string.CompareOrdinal( a, b );
		} );
		_ranked[field.Name] = ids;
		return ids;
	}
}
