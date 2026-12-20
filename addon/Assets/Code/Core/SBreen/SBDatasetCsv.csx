/// <summary>Comma-separated, rectangular text. A single cursor consumes every cell including embedded quoted line breaks.</summary>
public sealed class SBDatasetCsv
{
	List<string> _cells = new List<string>();
	int _columns;
	int _rows;
	int _at;

	string Field( string text )
	{
		if ( _at == text.Length ) return "";
		var start = _at;
		if ( text[_at] != '"' )
		{
			while ( _at < text.Length && text[_at] != ',' && text[_at] != '\r' && text[_at] != '\n' )
			{
				if ( text[_at] == '"' ) return null;
				_at++;
			}
			return text.Substring( start, _at - start );
		}
		_at++;
		var escaped = false;
		while ( _at < text.Length )
		{
			if ( text[_at++] != '"' ) continue;
			if ( _at == text.Length || text[_at] != '"' )
			{
				var value = text.Substring( start + 1, _at - start - 2 );
				return escaped ? value.Replace( "\"\"", "\"" ) : value;
			}
			escaped = true;
			_at++;
		}
		return null;
	}

	bool Read( string text )
	{
		while ( _at < text.Length )
		{
			var first = _cells.Count;
			for ( var i = 0; i <= SBVm.MaximumItems; i++ )
			{
				if ( _cells.Count == SBVm.MaximumItems ) return false;
				var field = Field( text );
				if ( field is null ) return false;
				_cells.Add( field );
				if ( _at == text.Length || text[_at] != ',' ) break;
				_at++;
			}
			if ( _rows == 0 ) _columns = _cells.Count - first;
			else if ( _columns != _cells.Count - first ) return false;
			_rows++;
			if ( _at == text.Length ) break;
			if ( text[_at] == '\r' ) _at++;
			if ( _at == text.Length || text[_at++] != '\n' ) return false;
		}
		return true;
	}

	List<string> Row( int row )
	{
		var fields = new List<string>();
		for ( var i = 0; i < _columns; i++ ) fields.Add( _cells[row * _columns + i] );
		return fields;
	}

	static bool Quote( string field ) => field == "" || field.Contains( ',' ) || field.Contains( '"' ) || field.Contains( '\n' ) || field.Contains( '\r' );

	static string Append( string text, List<string> fields )
	{
		if ( fields.Count == 0 ) throw new Exception( "A CSV row needs a field." );
		var newline = text.Length > 0 && text[text.Length - 1] != '\n';
		var size = text.Length + (newline ? 2 : 0) + fields.Count - 1;
		foreach ( var field in fields )
		{
			size += field.Length;
			if ( Quote( field ) )
			{
				size += 2;
				foreach ( var c in field ) if ( c == '"' ) size++;
			}
			SBDatasets.CheckSize( size );
		}
		var output = new StringBuilder( text );
		if ( newline ) output.Append( "\r\n" );
		for ( var i = 0; i < fields.Count; i++ )
		{
			if ( i > 0 ) output.Append( ',' );
			var field = fields[i];
			if ( !Quote( field ) ) output.Append( field );
			else
			{
				output.Append( '"' );
				foreach ( var c in field )
				{
					if ( c == '"' ) output.Append( '"' );
					output.Append( c );
				}
				output.Append( '"' );
			}
		}
		return output.ToString();
	}

	public static SBValue Call( string name, List<SBValue> args )
	{
		var text = args[0].Text;
		if ( name == "csv.format" ) return SBDataValue.Text( Append( "", SBDatasets.Fields( text ) ) );
		var csv = new SBDatasetCsv();
		var valid = csv.Read( text );
		if ( name == "csv.valid" ) return SBDataValue.Bool( valid );
		if ( !valid ) throw new Exception( "Expected rectangular CSV with up to 32 cells." );
		switch ( name )
		{
			case "csv.rows": return SBDataValue.Int( csv._rows );
			case "csv.columns": return SBDataValue.Int( csv._columns );
			case "csv.cell":
				var row = SBDatasets.Index( args[1], csv._rows );
				var col = SBDatasets.Index( args[2], csv._columns );
				return SBDataValue.Text( csv._cells[row * csv._columns + col] );
			case "csv.row": return SBDataValue.Text( SBDatasets.Pack( csv.Row( SBDatasets.Index( args[1], csv._rows ) ) ) );
			case "csv.record":
				var index = SBDatasets.Index( args[1], csv._rows );
				if ( index == 0 ) throw new Exception( "Row zero supplies CSV headers, not data." );
				return SBDataValue.Text( SBDatasetDict.Zip( csv.Row( 0 ), csv.Row( index ) ) );
			case "csv.find":
			case "csv.column":
				var column = SBDatasets.Index( args[1], csv._columns );
				var fields = name == "csv.find" ? null : new List<string>();
				for ( var i = 0; i < csv._rows; i++ )
				{
					var value = csv._cells[i * csv._columns + column];
					if ( fields is not null ) fields.Add( value );
					else if ( value == args[2].Text ) return SBDataValue.Int( i );
				}
				return fields is null ? SBDataValue.Int( -1 ) : SBDataValue.Text( SBDatasets.Pack( fields ) );
			case "csv.append":
				var next = SBDatasets.Fields( args[1].Text );
				if ( csv._rows != 0 && next.Count != csv._columns ) throw new Exception( "CSV column count differs." );
				SBDatasets.CheckCount( csv._cells.Count + next.Count );
				return SBDataValue.Text( Append( text, next ) );
		}
		throw new Exception( "Unknown CSV operation." );
	}
}
