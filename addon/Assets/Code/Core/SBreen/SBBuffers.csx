/// <summary>One bounded, in-memory store per VM. Never retains a handle, host object or caller.</summary>
public sealed class SBBuffers
{
	public const int MaxKeys = 4096;
	public const int MaxSlots = 131072;
	int _slotsLimit;
	int _charactersLimit;
	Dictionary<string, int> _spatial;
	SuperuserRateLimiter _scans;
	Dictionary<string, SBBufferRing> _rings = new Dictionary<string, SBBufferRing>();
	List<string> _keys = new List<string>();
	List<double> _sorted;
	int _slots;
	int _characters;

	public SBBuffers( bool archive = false )
	{
		_slotsLimit = archive ? MaxSlots : 16384;
		_charactersLimit = archive ? 20971520 : 1048576;
	}

	/// <summary>The same samples in a store of their own. Neither sees what is done to the other.</summary>
	public SBBuffers Copy()
	{
		var copy = new SBBuffers { _slotsLimit = _slotsLimit, _charactersLimit = _charactersLimit, _slots = _slots, _characters = _characters, _scans = _scans };
		if ( _spatial is not null ) copy._spatial = new Dictionary<string, int>( _spatial );
		foreach ( var key in _keys )
		{
			copy._keys.Add( key );
			copy._rings.Add( key, _rings[key].Copy() );
		}
		return copy;
	}

	public int Size => _keys.Count;
	public string Key( int index ) => _keys[index];
	public SBBufferRing Ring( string key ) => _rings[key];

	static bool Matches( string key, string pattern )
	{
		var star = pattern.IndexOf( '*' );
		if ( star < 0 ) return key.StartsWith( pattern, System.StringComparison.Ordinal );
		var suffix = pattern.Length - star - 1;
		return key.Length >= pattern.Length - 1 && string.CompareOrdinal( key, 0, pattern, 0, star ) == 0
			&& string.CompareOrdinal( key, key.Length - suffix, pattern, star + 1, suffix ) == 0;
	}

	bool Spatial( string pattern, long field )
	{
		if ( pattern.Length > 129 || field < 0 || field >= SBVm.MaximumItems || pattern.IndexOf( '*' ) != pattern.LastIndexOf( '*' ) ) return false;
		_spatial ??= new Dictionary<string, int>();
		if ( _spatial.ContainsKey( pattern ) ) return _spatial[pattern] == field;
		if ( _spatial.Count >= 8 ) return false;
		foreach ( var key in _keys ) if ( Matches( key, pattern ) ) return false;
		_spatial.Add( pattern, (int)field );
		return true;
	}

	string Near( string pattern, List<SBValue> args, double now )
	{
		if ( _spatial is null || !_spatial.ContainsKey( pattern ) || _spatial[pattern] != SuperuserArgumentParser.ReadInteger( args[1].Text ) ) return "";
		var center = SBGeometry.Single( args[2].Text );
		var radius = SuperuserArgumentParser.ReadNumber( args[3].Text );
		var since = SuperuserArgumentParser.ReadNumber( args[4].Text );
		var limit = args.Count > 5 ? SuperuserArgumentParser.ReadInteger( args[5].Text ) : 96;
		var until = args.Count > 6 ? SuperuserArgumentParser.ReadNumber( args[6].Text ) : SuperuserArgumentParser.MaximumMagnitude;
		if ( center is null || radius < 0 || limit < 1 || limit > 96 || until < since ) return "";
		// Charge the reserved slots, even on a miss. The script instruction budget alone cannot bound a nested host scan.
		_scans ??= new SuperuserRateLimiter( 4 * MaxSlots, 8 * MaxSlots );
		if ( !_scans.Allow( "near", now, Math.Max( 1, _slots ) ) ) return "";
		var found = new List<string>();
		int length = 0;
		foreach ( var key in _keys )
		{
			if ( key.Contains( ',' ) || key.Contains( '*' ) || !Matches( key, pattern ) || !_rings[key].Near( center, radius * radius, since, until ) ) continue;
			length += key.Length + (found.Count == 0 ? 0 : 1);
			if ( length > SBVm.MaximumText ) break;
			found.Add( key );
			if ( found.Count == limit ) break;
		}
		return string.Join( ",", found );
	}

	bool Push( string key, SBBufferRing ring, List<SBValue> args, double now )
	{
		var capacity = SuperuserArgumentParser.ReadInteger( args[1].Text );
		var value = args[2];
		if ( capacity < 1 || capacity > 256 || key.Length == 0 || key.Length > 128 ) return false;
		if ( ring is null )
		{
			if ( _keys.Count >= MaxKeys || _slots + capacity > _slotsLimit || _characters + value.Text.Length > _charactersLimit ) return false;
			ring = new SBBufferRing( (int)capacity );
			if ( _spatial is not null )
			{
				int index = -1;
				foreach ( var pattern in _spatial.Keys )
				{
					if ( !Matches( key, pattern ) ) continue;
					if ( index != -1 && index != _spatial[pattern] ) return false;
					index = _spatial[pattern];
				}
				if ( index >= 0 ) ring.Spatial( index );
			}
			_rings.Add( key, ring );
			_keys.Add( key );
			_slots += (int)capacity;
		}
		else if ( ring.Capacity != capacity ) return false;
		var growth = ring.Growth( value.Text );
		if ( _characters + growth > _charactersLimit ) return false;
		ring.Push( value, args.Count > 3 ? SuperuserArgumentParser.ReadNumber( args[3].Text ) : now, growth );
		_characters += growth;
		return true;
	}

	public SBValue Call( string name, List<SBValue> args, double now )
	{
		if ( name == "buffer.size" ) return SBDataValue.Int( _keys.Count );
		var key = args[0].Text;
		if ( name == "buffer.key" )
		{
			var position = SuperuserArgumentParser.ReadInteger( key );
			return SBDataValue.Text( position < 0 || position >= _keys.Count ? "" : _keys[(int)position] );
		}
		if ( name == "buffer.spatial" ) return SBDataValue.Bool( Spatial( key, SuperuserArgumentParser.ReadInteger( args[1].Text ) ) );
		if ( name == "buffer.near" ) return SBDataValue.Text( Near( key, args, now ) );
		var ring = _rings.ContainsKey( key ) ? _rings[key] : null;
		if ( name == "buffer.push" ) return SBDataValue.Bool( Push( key, ring, args, now ) );
		if ( name == "buffer.clear" || name == "buffer.shift" )
		{
			if ( ring is not null )
			{
				if ( name == "buffer.shift" && ring.Count > 1 )
				{
					var text = ring.Shift();
					_characters -= text.Length;
					return SBDataValue.Text( text );
				}
				_slots -= ring.Capacity;
				_characters -= ring.Characters;
				_keys.Remove( key );
				_rings.Remove( key );
			}
			return name == "buffer.shift" ? SBDataValue.Text( ring is null ? "" : ring.At( 0 ) ) : null;
		}
		if ( name == "buffer.count" )
		{
			if ( ring is null || args.Count == 1 ) return SBDataValue.Int( ring is null ? 0 : ring.Count );
			var until = args.Count > 2 ? SuperuserArgumentParser.ReadNumber( args[2].Text ) : SuperuserArgumentParser.MaximumMagnitude;
			return SBDataValue.Int( ring.CountBetween( SuperuserArgumentParser.ReadNumber( args[1].Text ), until ) );
		}
		if ( name == "buffer.index" ) return SBDataValue.Int( ring is null ? -1 : ring.Index( SuperuserArgumentParser.ReadNumber( args[1].Text ) ) );
		if ( name == "buffer.stat" )
		{
			if ( ring is null ) return SBDataValue.Number( 0 );
			var stat = args[1].Text;
			if ( stat == "median" )
			{
				_sorted ??= new List<double>();
				_sorted.Clear();
			}
			var since = args.Count > 2 ? SuperuserArgumentParser.ReadNumber( args[2].Text ) : -SuperuserArgumentParser.MaximumMagnitude;
			var until = args.Count > 3 ? SuperuserArgumentParser.ReadNumber( args[3].Text ) : SuperuserArgumentParser.MaximumMagnitude;
			var result = ring.Stat( stat, since, until, stat == "median" ? _sorted : null );
			if ( !double.IsFinite( result ) || Math.Abs( result ) > SuperuserArgumentParser.MaximumMagnitude ) throw new Exception( "Buffer statistic out of range." );
			return SBDataValue.Number( result );
		}
		var index = SuperuserArgumentParser.ReadInteger( args[1].Text );
		var found = ring is not null && index >= 0 && index < ring.Count;
		if ( name == "buffer.at" ) return SBDataValue.Text( found ? ring.At( (int)index ) : "" );
		if ( name == "buffer.time" ) return SBDataValue.Number( found ? ring.Time( (int)index ) : 0 );
		throw new Exception( "Unknown buffer operation." );
	}
}
