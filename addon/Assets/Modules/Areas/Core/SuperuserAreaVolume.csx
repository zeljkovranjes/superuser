/// <summary>Bounds are also the broad-phase test for polygons. Older boxes have no points.</summary>
public sealed class SuperuserAreaVolume
{
	public string Name;
	public string Message;
	float _minX, _minY, _minZ, _maxX, _maxY, _maxZ;
	List<float> _xs;
	List<float> _ys;

	public bool Contains( float x, float y, float z )
	{
		if ( !SuperuserAreasShape.Box( x, y, z, _minX, _minY, _minZ, _maxX, _maxY, _maxZ ) ) return false;
		return _xs is null || SuperuserAreasShape.Polygon( x, y, z, _minZ, _maxZ, _xs, _ys );
	}

	static float Number( string text )
	{
		if ( !SuperuserArgumentParser.IsNumber( text ) ) throw new Exception( "Use decimal coordinates, for example -32.5." );
		return (float)SuperuserArgumentParser.ReadNumber( text );
	}

	void Point( float x, float y )
	{
		if ( _xs is null )
		{
			_xs = new List<float>();
			_ys = new List<float>();
			_minX = _maxX = x;
			_minY = _maxY = y;
		}
		if ( _xs.Count >= 64 ) throw new Exception( "An area can have up to 64 points." );
		_xs.Add( x );
		_ys.Add( y );
		_minX = MathF.Min( _minX, x );
		_maxX = MathF.Max( _maxX, x );
		_minY = MathF.Min( _minY, y );
		_maxY = MathF.Max( _maxY, y );
	}

	void CheckPolygon()
	{
		if ( _xs is null || _xs.Count < 3 ) throw new Exception( "Give at least three points as x,y pairs." );
		double area = 0;
		var j = _xs.Count - 1;
		for ( var i = 0; i < _xs.Count; i++ )
		{
			area += (double)_xs[j] * _ys[i] - (double)_xs[i] * _ys[j];
			j = i;
		}
		if ( area == 0 ) throw new Exception( "The polygon needs a nonzero area." );
	}

	public static SuperuserAreaVolume Parse( string name, string detail )
	{
		var volume = new SuperuserAreaVolume();
		volume.Name = (name ?? "").Trim();
		if ( volume.Name == "" || volume.Name.Length > 64 ) throw new Exception( "Use a name of 1 to 64 characters." );
		var parts = (detail ?? "").Split( ' ', StringSplitOptions.RemoveEmptyEntries );
		var next = 0;
		if ( parts.Length >= 7 && parts[0] == "box" )
		{
			volume._minX = Number( parts[1] );
			volume._minY = Number( parts[2] );
			volume._minZ = Number( parts[3] );
			volume._maxX = Number( parts[4] );
			volume._maxY = Number( parts[5] );
			volume._maxZ = Number( parts[6] );
			next = 7;
		}
		else if ( parts.Length >= 6 && parts[0] == "polygon" )
		{
			volume._minZ = Number( parts[1] );
			volume._maxZ = Number( parts[2] );
			next = 3;
			while ( next < parts.Length )
			{
				var pair = parts[next].Split( ',' );
				if ( pair.Length != 2 || !SuperuserArgumentParser.IsNumber( pair[0] ) ) break;
				volume.Point( Number( pair[0] ), Number( pair[1] ) );
				next++;
			}
			volume.CheckPolygon();
		}
		else throw new Exception( "Use /area add <name> box minx miny minz maxx maxy maxz message or polygon minz maxz x,y x,y x,y ... message." );
		if ( volume._maxX < volume._minX || volume._maxY < volume._minY || volume._maxZ < volume._minZ )
			throw new Exception( "The minimum coordinates must not exceed the maximums." );
		volume.Message = string.Join( " ", parts, next, parts.Length - next );
		if ( volume.Message.Length > 200 ) throw new Exception( "Use up to 200 characters for the enter message." );
		return volume;
	}

	public JsonObject Write()
	{
		var json = new JsonObject();
		json["name"] = JsonValue.Create( Name );
		json["box"] = JsonValue.Create( _xs is null );
		json["minx"] = JsonValue.Create( _minX );
		json["miny"] = JsonValue.Create( _minY );
		json["minz"] = JsonValue.Create( _minZ );
		json["maxx"] = JsonValue.Create( _maxX );
		json["maxy"] = JsonValue.Create( _maxY );
		json["maxz"] = JsonValue.Create( _maxZ );
		json["message"] = JsonValue.Create( Message );
		if ( _xs is not null )
		{
			var points = new JsonArray();
			for ( var i = 0; i < _xs.Count; i++ )
			{
				points.Add( JsonValue.Create( _xs[i] ) );
				points.Add( JsonValue.Create( _ys[i] ) );
			}
			json["points"] = points;
		}
		return json;
	}

	public static SuperuserAreaVolume Read( JsonObject json )
	{
		var volume = new SuperuserAreaVolume();
		volume.Name = SuperuserJson.Text( json, "name", 64, "area" );
		volume.Message = SuperuserJson.Text( json, "message", 200, "area" );
		volume._minZ = json["minz"].GetValue<float>();
		volume._maxZ = json["maxz"].GetValue<float>();
		if ( json["box"] is not null && !json["box"].GetValue<bool>() )
		{
			var points = SuperuserJson.Array( json, "points", 128, "area" );
			if ( points.Count % 2 != 0 ) throw new Exception( "Incomplete area point." );
			for ( var i = 0; i < points.Count; i += 2 ) volume.Point( points[i].GetValue<float>(), points[i + 1].GetValue<float>() );
			volume.CheckPolygon();
		}
		else
		{
			volume._minX = json["minx"].GetValue<float>();
			volume._minY = json["miny"].GetValue<float>();
			volume._maxX = json["maxx"].GetValue<float>();
			volume._maxY = json["maxy"].GetValue<float>();
		}
		return volume;
	}
}
