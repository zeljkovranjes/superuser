/// <summary>Immutable live projection. A short manifest names all the cells; only cells missing
/// from the last complete lease snapshot follow it. Never infer possession from individual pieces.</summary>
public sealed class SBDesignPublication
{
	public HashSet<string> Ids = new HashSet<string>();
	List<string> _ids = new List<string>();
	List<SBDesign> _values = new List<SBDesign>();
	List<List<string>> _pieces = new List<List<string>>();
	List<List<string>> _tagged = new List<List<string>>();
	Dictionary<int, List<string>> _plans = new Dictionary<int, List<string>>();
	string _header;
	string _tag = Guid.NewGuid().ToString( "N" );
	int _revision;

	public SBDesignPublication( SBDesignBook book, SBDesignPublication previous, Func<string, List<string>> split )
	{
		_revision = book.Revision;
		// A settings change may replace the live projection without a disk write.
		if ( previous is not null && _revision <= previous._revision )
			_revision = previous._revision == int.MaxValue ? 1 : previous._revision + 1;
		var names = new List<string>();
		var refs = new List<string>();
		refs.Add( Add( book.Active ?? book.Settings ?? book.Schema.Initial(), previous, split ) );
		foreach ( var name in book.Links.Keys )
		{
			names.Add( name );
			refs.Add( Add( book.Links[name], previous, split ) );
		}
		var header = new JsonObject();
		if ( book.Schema.Shared )
		{
			refs.Add( Add( book.Shared, previous, split ) );
			header["shared"] = JsonValue.Create( true );
		}
		header["op"] = JsonValue.Create( book.Active is not null ? "live" : book.Settings is not null ? "settings" : "defaults" );
		if ( book.Settings is not null ) header["generation"] = JsonValue.Create( book.Generation );
		header["revision"] = JsonValue.Create( _revision );
		header["name"] = JsonValue.Create( book.Active is not null ? book.Name : book.Settings is not null ? "" : book.Schema.First );
		header["names"] = SuperuserJson.TextArray( names );
		header["refs"] = SuperuserJson.TextArray( refs );
		_header = _tag + header.ToJsonString();
	}

	string Add( SBDesign value, SBDesignPublication previous, Func<string, List<string>> split )
	{
		for ( int i = 0; i < _values.Count; i++ ) if ( value.Same( _values[i] ) ) return _ids[i];
		var id = _revision + "." + _ids.Count;
		List<string> pieces = null;
		if ( previous is not null )
		{
			for ( int i = 0; i < previous._values.Count; i++ )
			{
				if ( !value.Same( previous._values[i] ) ) continue;
				id = previous._ids[i];
				pieces = previous._pieces[i];
				break;
			}
		}
		if ( pieces is null )
		{
			// JSON strings escape line breaks; framing is independent of user text and document order.
			pieces = split( "\n" + id + "\n" + value.Export() );
		}
		_ids.Add( id );
		Ids.Add( id );
		_values.Add( value );
		_pieces.Add( pieces );
		_tagged.Add( null );
		return id;
	}

	public List<string> Parts( HashSet<string> known )
	{
		var mask = 0;
		for ( int i = 0; i < _ids.Count; i++ ) if ( known is null || !known.Contains( _ids[i] ) ) mask |= 1 << i;
		if ( _plans.ContainsKey( mask ) ) return _plans[mask];
		var result = new List<string> { _header };
		var length = _header.Length - SBDesignTransfer.Tag;
		for ( int i = 0; i < _ids.Count; i++ )
		{
			if ( (mask & (1 << i)) == 0 ) continue;
			// An unchanged cell needs no new strings unless someone actually lacks it.
			if ( _tagged[i] is null )
			{
				var tagged = new List<string>();
				foreach ( var piece in _pieces[i] ) tagged.Add( _tag + piece );
				_tagged[i] = tagged;
			}
			foreach ( var piece in _tagged[i] )
			{
				result.Add( piece );
				length += piece.Length - SBDesignTransfer.Tag;
			}
		}
		// Keep ordinary small updates to one RPC. Large variants share the original strings.
		if ( length <= SBDesignTransfer.Chunk && result.Count > 1 )
		{
			var text = new StringBuilder();
			text.Append( _header );
			for ( int i = 1; i < result.Count; i++ ) text.Append( result[i], SBDesignTransfer.Tag, result[i].Length - SBDesignTransfer.Tag );
			result.Clear();
			result.Add( text.ToString() );
		}
		if ( _plans.Count < 32 ) _plans.Add( mask, result );
		return result;
	}
}
