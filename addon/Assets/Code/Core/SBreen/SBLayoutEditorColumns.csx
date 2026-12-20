/// <summary>Column order and captions belong to the draft even when hidden. Only visible columns go on the wire.</summary>
public sealed class SBLayoutEditorColumns
{
	List<string> _order = new List<string>();
	Dictionary<string, string> _captions = new Dictionary<string, string>();
	HashSet<string> _visible = new HashSet<string>();
	List<string> _columns;

	public SBLayoutEditorColumns( List<string> columns, string[] available )
	{
		_columns = columns;
		foreach ( var token in columns )
		{
			var colon = token.IndexOf( ':' );
			var id = colon < 0 ? token : token.Substring( 0, colon );
			_order.Add( id );
			_visible.Add( id );
			_captions[id] = colon < 0 ? "" : token.Substring( colon + 1 );
		}
		foreach ( var id in available )
		{
			if ( _captions.ContainsKey( id ) ) continue;
			_order.Add( id );
			_captions[id] = "";
		}
	}

	public int Count => _order.Count;
	public string At( int index ) => _order[index];
	public string Caption( string id ) => _captions[id];
	public bool Visible( string id ) => _visible.Contains( id );
	public bool Required( string id ) => _visible.Count == 1 && Visible( id );

	public void Toggle( string id )
	{
		if ( Required( id ) ) return;
		if ( !_visible.Remove( id ) ) _visible.Add( id );
		Project();
	}

	public void Move( string id, int offset )
	{
		var index = _order.IndexOf( id );
		var next = index + offset;
		if ( next < 0 || next >= Count ) return;
		_order.RemoveAt( index );
		_order.Insert( next, id );
		Project();
	}

	public bool Rename( string id, string label )
	{
		var text = label.Trim();
		if ( text.Contains( "," ) || text.Contains( ":" ) || SBChatText.Clean( text, 24 ) != text ) return false;
		_captions[id] = text;
		Project();
		return true;
	}

	void Project()
	{
		_columns.Clear();
		foreach ( var id in _order )
		{
			if ( !Visible( id ) ) continue;
			var caption = Caption( id );
			_columns.Add( caption == "" ? id : id + ":" + caption );
		}
	}
}
