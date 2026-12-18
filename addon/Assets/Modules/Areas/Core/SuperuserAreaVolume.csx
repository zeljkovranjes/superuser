/// <summary>
/// One area: a box (typed with /area add, older saves) or a polygon between a floor and a ceiling. The bounds are also
/// the broad-phase test for polygons. Areas drawn in the builder also keep each corner's ground height, how far the
/// area reaches above the highest corner (Height) and below the lowest (Depth), so they can be edited again.
/// </summary>
public sealed class SuperuserAreaVolume
{
	public const int MaxPoints = 64;
	public const int MaxName = 64;
	public const int MaxMessage = 200;
	public const int MaxHeight = 16384;
	public const int MaxReach = 65536;
	public const int MaxTitle = 64;
	public const int MaxSubtitle = 128;
	public const string DefaultColour = "#39DCAC";
	// The prop-zone builder's outline colours, in its order
	const string Colours = "#39DCAC,#50BFFF,#AC83FF,#FF6483,#FFAB48,#F3E55C,#FFFFFF";
	const string EditUsage = "Use /area edit <name> [color] [height] [depth], e.g. /area edit spawn #39DCAC 256 8.";

	public string Name { get; set; }
	public string Message { get; set; } = "";
	public string Colour { get; set; } = DefaultColour;
	/// <summary>Builder areas: units above the highest corner.</summary>
	public int Height { get; set; } = 256;
	/// <summary>Builder areas: units below the lowest corner.</summary>
	public int Depth { get; set; } = 8;
	/// <summary>A disabled area keeps its shape and rules but applies nothing.</summary>
	public bool Enabled { get; set; } = true;
	/// <summary>Shown in the middle of the screen on entering (with <see cref="Subtitle"/>) when the notify rule is on.</summary>
	public string Title { get; set; } = "";
	public string Subtitle { get; set; } = "";
	/// <summary>Shown to a player leaving the area (notify rule on).</summary>
	public string Exit { get; set; } = "";
	public SuperuserAreaRules Rules { get; private set; } = new SuperuserAreaRules();
	float _minX, _minY, _minZ, _maxX, _maxY, _maxZ;
	List<float> _xs;
	List<float> _ys;
	List<float> _zs;
	// The space it takes, for overlaps (smaller wins); worked out again after a change
	float _size = -1f;

	public bool IsBox => _xs is null;
	public int Count => _xs is null ? 0 : _xs.Count;
	public float Floor => _minZ;
	public float Ceiling => _maxZ;
	public float PointX( int index ) => _xs[index];
	public float PointY( int index ) => _ys[index];
	public float Ground( int index ) => _zs is null ? _minZ : _zs[index];
	public float LowX => _minX;
	public float LowY => _minY;
	public float HighX => _maxX;
	public float HighY => _maxY;

	/// <summary>Whether it is on and has any rule on, or an entry message: the areas the server has to watch.</summary>
	public bool Active => Enabled && (Message != "" || Rules.Any());

	/// <summary>The space it takes (floor area times height), the overlap tiebreak: the smaller area wins.</summary>
	public float Size()
	{
		if ( _size >= 0f ) return _size;
		var floor = (double)(_maxX - _minX) * (_maxY - _minY);
		if ( _xs is not null && _xs.Count >= 3 )
		{
			var area = 0.0;
			var j = _xs.Count - 1;
			for ( var i = 0; i < _xs.Count; i++ )
			{
				area += (double)_xs[j] * _ys[i] - (double)_xs[i] * _ys[j];
				j = i;
			}
			floor = Math.Abs( area ) * 0.5;
		}
		_size = (float)(floor * Math.Max( 0.0, (double)(_maxZ - _minZ) ));
		return _size;
	}

	/// <summary>Whether a box (an object's bounds) touches the area: the prop-free zones' test.</summary>
	public bool Overlaps( float x0, float y0, float z0, float x1, float y1, float z1 )
	{
		if ( z0 > _maxZ || z1 < _minZ || x0 > _maxX || x1 < _minX || y0 > _maxY || y1 < _minY ) return false;
		if ( _xs is null ) return true;
		var n = _xs.Count;
		if ( n < 3 ) return false;
		var inside = false;
		var a = n - 1;
		for ( var b = 0; b < n; b++ )
		{
			var ax = _xs[a];
			var ay = _ys[a];
			var bx = _xs[b];
			var by = _ys[b];
			if ( (ay > y0) != (by > y0) && (Side( ax, ay, bx, by, x0, y0 ) > 0.0) == (by > ay) ) inside = !inside;
			if ( MathF.Max( ax, bx ) >= x0 && MathF.Min( ax, bx ) <= x1 && MathF.Max( ay, by ) >= y0 && MathF.Min( ay, by ) <= y1 )
			{
				var side = Side( ax, ay, bx, by, (x0 + x1) * 0.5f, (y0 + y1) * 0.5f );
				if ( Math.Abs( side ) <= MathF.Abs( bx - ax ) * (y1 - y0) * 0.5f + MathF.Abs( by - ay ) * (x1 - x0) * 0.5f ) return true;
			}
			a = b;
		}
		return inside;
	}

	/// <summary>Null when the texts fit (title, subtitle, exit message), else why not.</summary>
	public static string TextProblem( string title, string subtitle, string exit )
	{
		if ( (title ?? "").Length > MaxTitle ) return $"Use up to {MaxTitle} characters for the title.";
		if ( (subtitle ?? "").Length > MaxSubtitle ) return $"Use up to {MaxSubtitle} characters for the subtitle.";
		return MessageProblem( exit );
	}

	/// <summary>Where <see cref="Out"/> last pointed.</summary>
	public float OutX { get; private set; }
	public float OutY { get; private set; }

	/// <summary>
	/// The nearest spot outside the area for someone at x, y: straight across the closest side of its bounds and
	/// <paramref name="margin"/> units past it (read it from <see cref="OutX"/> and <see cref="OutY"/>). For a player
	/// who may not be inside and has no earlier spot outside to go back to (they spawned inside, or the rule was
	/// switched on around them).
	/// </summary>
	public void Out( float x, float y, float margin )
	{
		var west = x - _minX;
		var east = _maxX - x;
		var south = y - _minY;
		var north = _maxY - y;
		var least = Math.Min( Math.Min( west, east ), Math.Min( south, north ) );
		OutX = x;
		OutY = y;
		if ( least == west ) OutX = _minX - margin;
		else if ( least == east ) OutX = _maxX + margin;
		else if ( least == south ) OutY = _minY - margin;
		else OutY = _maxY + margin;
	}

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
		}
		if ( _xs.Count >= MaxPoints ) throw new Exception( $"An area can have up to {MaxPoints} points." );
		if ( _xs.Count == 0 )
		{
			_minX = _maxX = x;
			_minY = _maxY = y;
		}
		_size = -1f;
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
		var area = 0.0;
		var j = _xs.Count - 1;
		for ( var i = 0; i < _xs.Count; i++ )
		{
			area += (double)_xs[j] * _ys[i] - (double)_xs[i] * _ys[j];
			j = i;
		}
		if ( area == 0.0 ) throw new Exception( "The polygon needs a nonzero area." );
	}

	/// <summary>The typed form: box minx miny minz maxx maxy maxz message, or polygon minz maxz x,y x,y x,y ... message.</summary>
	public static SuperuserAreaVolume Parse( string name, string detail )
	{
		var volume = new SuperuserAreaVolume();
		volume.Name = (name ?? "").Trim();
		if ( volume.Name == "" || volume.Name.Length > MaxName ) throw new Exception( $"Use a name of 1 to {MaxName} characters." );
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
		var problem = MessageProblem( volume.Message );
		if ( problem is not null ) throw new Exception( problem );
		return volume;
	}

	/// <summary>Null when a builder area may take this name (it is also how the menu suggests it), else why not.</summary>
	public static string NameProblem( string name )
	{
		if ( SuperuserKey.IsValid( name ) && name.Length <= MaxName ) return null;
		return $"Give an area name of up to {MaxName} lowercase letters, digits, - or _, e.g. /area edit spawn.";
	}

	public static string MessageProblem( string message )
	{
		if ( (message ?? "").Length <= MaxMessage ) return null;
		return $"Use up to {MaxMessage} characters for the enter message.";
	}

	static bool IsColour( string text ) => text is not null && text.Length == 7 && SuperuserPrefixColor.ParseHex( text ) >= 0.0;

	/// <summary>An empty polygon for the builder, reaching 256 units above its highest corner and 8 below its lowest.</summary>
	public static SuperuserAreaVolume Draft( string name )
	{
		var volume = new SuperuserAreaVolume();
		volume.Name = name;
		volume._xs = new List<float>();
		volume._ys = new List<float>();
		volume._zs = new List<float>();
		return volume;
	}

	/// <summary>A builder copy of this area with the same shape, message and colour. A box becomes its four corners.</summary>
	public SuperuserAreaVolume Editable()
	{
		var copy = Draft( Name );
		copy.Message = Message;
		copy.Colour = Colour;
		copy.CopyFrom( this );
		copy.Height = _zs is null ? (int)Math.Clamp( MathF.Ceiling( _maxZ - _minZ ), 0f, (float)MaxReach ) : Height;
		copy.Depth = _zs is null ? 0 : Depth;
		if ( _xs is null )
		{
			copy.Add( _minX, _minY, _minZ );
			copy.Add( _maxX, _minY, _minZ );
			copy.Add( _maxX, _maxY, _minZ );
			copy.Add( _minX, _maxY, _minZ );
			return copy;
		}
		for ( var i = 0; i < _xs.Count; i++ ) copy.Add( _xs[i], _ys[i], Ground( i ) );
		return copy;
	}

	/// <summary>Builder: adds a corner where the aim met the ground. Null when added, else why not.</summary>
	public string Add( float x, float y, float ground )
	{
		if ( _zs is null ) return "This area isn't being drawn.";
		if ( _xs.Count >= MaxPoints ) return $"At most {MaxPoints} points per area.";
		if ( !float.IsFinite( x ) || !float.IsFinite( y ) || !float.IsFinite( ground ) ) return "That point is out of range.";
		Point( x, y );
		_zs.Add( ground );
		Bounds();
		return null;
	}

	/// <summary>The preview and the saved height both measure up from the highest floor pin.</summary>
	public int AimedHeight( float z ) => (int)Math.Clamp( MathF.Round( z - (_maxZ - Height) ), 16f, (float)MaxHeight );

	public string AimTop( float z )
	{
		if ( _zs is null || !float.IsFinite( z ) ) return "Aim at a height in the world.";
		var problem = Problem();
		if ( problem is not null ) return problem;
		Height = AimedHeight( z );
		Bounds();
		return null;
	}

	/// <summary>Builder: removes the last corner.</summary>
	public void Undo()
	{
		if ( _zs is null || _xs.Count == 0 ) return;
		var last = _xs.Count - 1;
		_xs.RemoveAt( last );
		_ys.RemoveAt( last );
		_zs.RemoveAt( last );
		var xs = _xs;
		var ys = _ys;
		_xs = new List<float>();
		_ys = new List<float>();
		for ( var i = 0; i < xs.Count; i++ ) Point( xs[i], ys[i] );
		Bounds();
	}

	// Builder: the floor and ceiling follow the corners' ground heights
	void Bounds()
	{
		if ( _zs is null || _zs.Count == 0 ) return;
		var low = _zs[0];
		var high = low;
		for ( var i = 1; i < _zs.Count; i++ )
		{
			low = MathF.Min( low, _zs[i] );
			high = MathF.Max( high, _zs[i] );
		}
		_minZ = low - Depth;
		_maxZ = high + Height;
		_size = -1f;
	}

	/// <summary>Takes <paramref name="other"/>'s switch, texts and rules (not its name, shape or colour).</summary>
	public void CopyFrom( SuperuserAreaVolume other )
	{
		Enabled = other.Enabled;
		Message = other.Message;
		Title = other.Title;
		Subtitle = other.Subtitle;
		Exit = other.Exit;
		Rules.CopyFrom( other.Rules );
	}

	/// <summary>Builder: the next outline colour.</summary>
	public void NextColour()
	{
		var list = Colours.Split( ',' );
		for ( var i = 0; i < list.Length; i++ )
		{
			if ( list[i] != Colour ) continue;
			Colour = list[(i + 1) % list.Length];
			return;
		}
		Colour = list[0];
	}

	/// <summary>Applies /area edit options: a #RRGGBB colour, then the height above the highest corner, then the depth below the lowest. Null when applied.</summary>
	public string Options( string detail )
	{
		var parts = (detail ?? "").Split( ' ', StringSplitOptions.RemoveEmptyEntries );
		if ( parts.Length > 3 ) return EditUsage;
		var colour = Colour;
		var height = Height;
		var depth = Depth;
		var numbers = 0;
		for ( var i = 0; i < parts.Length; i++ )
		{
			var part = parts[i];
			if ( part[0] == '#' )
			{
				if ( !IsColour( part ) ) return "Choose a color, e.g. #39DCAC.";
				colour = part.ToUpperInvariant();
				continue;
			}
			if ( !SuperuserArgumentParser.IsNumber( part ) || numbers > 1 ) return EditUsage;
			var value = SuperuserArgumentParser.ReadNumber( part );
			if ( value != Math.Floor( value ) ) return EditUsage;
			var most = (double)MaxHeight;
			if ( numbers == 0 && (value < 16.0 || value > most) ) return $"Use a height of 16 to {MaxHeight} units.";
			if ( numbers == 1 && (value < 0.0 || value > most) ) return $"Use a depth of 0 to {MaxHeight} units.";
			if ( numbers == 0 ) height = (int)value;
			else depth = (int)value;
			numbers++;
		}
		Colour = colour;
		Height = height;
		Depth = depth;
		Bounds();
		return null;
	}

	static double Side( float ax, float ay, float bx, float by, float cx, float cy )
		=> (double)(bx - ax) * (cy - ay) - (double)(by - ay) * (cx - ax);

	bool Crosses( int a, int b, int c, int d )
	{
		var ax = _xs[a];
		var ay = _ys[a];
		var bx = _xs[b];
		var by = _ys[b];
		var cx = _xs[c];
		var cy = _ys[c];
		var dx = _xs[d];
		var dy = _ys[d];
		if ( MathF.Max( ax, bx ) < MathF.Min( cx, dx ) || MathF.Min( ax, bx ) > MathF.Max( cx, dx ) ) return false;
		if ( MathF.Max( ay, by ) < MathF.Min( cy, dy ) || MathF.Min( ay, by ) > MathF.Max( cy, dy ) ) return false;
		return Side( ax, ay, bx, by, cx, cy ) * Side( ax, ay, bx, by, dx, dy ) <= 0.0
			&& Side( cx, cy, dx, dy, ax, ay ) * Side( cx, cy, dx, dy, bx, by ) <= 0.0;
	}

	/// <summary>Null when the outline can be saved: 3 or more corners, none repeated or in a straight line, edges not crossing.</summary>
	public string Problem()
	{
		var n = Count;
		if ( n < 3 || n > MaxPoints ) return $"Place 3 to {MaxPoints} points.";
		for ( var i = 0; i < n; i++ )
		{
			var b = (i + 1) % n;
			var c = (i + 2) % n;
			if ( Side( _xs[i], _ys[i], _xs[b], _ys[b], _xs[c], _ys[c] ) == 0.0 ) return "Remove duplicate points or corners on a straight line.";
			for ( var j = i + 2; j < n; j++ )
			{
				if ( i == 0 && j == n - 1 ) continue;
				if ( Crosses( i, b, j, (j + 1) % n ) ) return "The outline crosses itself. Undo the last point and try again.";
			}
		}
		return null;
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
		json["colour"] = JsonValue.Create( Colour );
		WriteRules( json );
		if ( _xs is null ) return json;
		var points = new JsonArray();
		for ( var i = 0; i < _xs.Count; i++ )
		{
			points.Add( JsonValue.Create( _xs[i] ) );
			points.Add( JsonValue.Create( _ys[i] ) );
		}
		json["points"] = points;
		if ( _zs is null ) return json;
		var ground = new JsonArray();
		for ( var i = 0; i < _zs.Count; i++ ) ground.Add( JsonValue.Create( _zs[i] ) );
		json["ground"] = ground;
		json["height"] = JsonValue.Create( Height );
		json["depth"] = JsonValue.Create( Depth );
		return json;
	}

	// Written only when set, so a file older versions read stays as they wrote it
	void WriteRules( JsonObject json )
	{
		if ( !Enabled ) json["enabled"] = JsonValue.Create( false );
		if ( Title != "" ) json["title"] = JsonValue.Create( Title );
		if ( Subtitle != "" ) json["subtitle"] = JsonValue.Create( Subtitle );
		if ( Exit != "" ) json["exit"] = JsonValue.Create( Exit );
		var rules = Rules.Write();
		if ( rules.Count > 0 ) json["rules"] = rules;
	}

	void ReadRules( JsonObject json )
	{
		if ( json["enabled"] is not null ) Enabled = json["enabled"].GetValue<bool>();
		if ( json["title"] is not null ) Title = SuperuserJson.Text( json, "title", MaxTitle, "area" );
		if ( json["subtitle"] is not null ) Subtitle = SuperuserJson.Text( json, "subtitle", MaxSubtitle, "area" );
		if ( json["exit"] is not null ) Exit = SuperuserJson.Text( json, "exit", MaxMessage, "area" );
		if ( json["rules"] is not null ) Rules = SuperuserAreaRules.Read( SuperuserJson.Object( json, "rules", "area" ) );
	}

	/// <summary>A saved area. Throws in plain words when it is damaged.</summary>
	public static SuperuserAreaVolume Read( JsonObject json ) => Load( json, false );

	/// <summary>A builder draft, which may have fewer than 3 corners.</summary>
	public static SuperuserAreaVolume ReadDraft( JsonObject json ) => Load( json, true );

	static SuperuserAreaVolume Load( JsonObject json, bool draft )
	{
		var volume = new SuperuserAreaVolume();
		volume.Name = SuperuserJson.Text( json, "name", MaxName, "area" );
		volume.Message = SuperuserJson.Text( json, "message", MaxMessage, "area" );
		if ( json["colour"] is not null )
		{
			var colour = SuperuserJson.Text( json, "colour", 7, "area" );
			if ( !IsColour( colour ) ) throw new Exception( "area: 'colour' must be a color like #39DCAC." );
			volume.Colour = colour;
		}
		volume.ReadRules( json );
		volume._minZ = json["minz"].GetValue<float>();
		volume._maxZ = json["maxz"].GetValue<float>();
		if ( json["box"] is not null && !json["box"].GetValue<bool>() )
		{
			volume.ReadPoints( json, draft );
			return volume;
		}
		volume._minX = json["minx"].GetValue<float>();
		volume._minY = json["miny"].GetValue<float>();
		volume._maxX = json["maxx"].GetValue<float>();
		volume._maxY = json["maxy"].GetValue<float>();
		return volume;
	}

	void ReadPoints( JsonObject json, bool draft )
	{
		var points = SuperuserJson.Array( json, "points", MaxPoints * 2, "area" );
		if ( points.Count % 2 != 0 ) throw new Exception( "Incomplete area point." );
		_xs = new List<float>();
		_ys = new List<float>();
		for ( var i = 0; i < points.Count; i += 2 ) Point( points[i].GetValue<float>(), points[i + 1].GetValue<float>() );
		if ( json["ground"] is not null ) ReadGround( json, points.Count / 2 );
		if ( !draft ) CheckPolygon();
	}

	void ReadGround( JsonObject json, int count )
	{
		var ground = SuperuserJson.Array( json, "ground", MaxPoints, "area" );
		if ( ground.Count != count ) throw new Exception( "area: 'ground' must hold one height per point." );
		var height = SuperuserJson.Long( json, "height", "area" );
		var depth = SuperuserJson.Long( json, "depth", "area" );
		var most = (long)MaxReach;
		if ( height < 0L || height > most || depth < 0L || depth > most ) throw new Exception( "area: 'height' or 'depth' is out of range." );
		_zs = new List<float>();
		for ( var i = 0; i < ground.Count; i++ ) _zs.Add( ground[i].GetValue<float>() );
		Height = (int)height;
		Depth = (int)depth;
	}
}
