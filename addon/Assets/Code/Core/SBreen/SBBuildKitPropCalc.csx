/// <summary>Asset path/name helpers and prop geometry calculations for sandbox building.</summary>
public static class SBBuildKitPropCalc
{
	const int MaxAssetLength = 256;
	const int MaxTitleLength = 128;

	public static SBValue Call( string name, List<SBValue> args )
	{
		switch ( name )
		{
			case "propcalc.asset_clean": return SBDataValue.Text( CleanAsset( args[0].Text ) );
			case "propcalc.asset_name": return SBDataValue.Text( AssetName( args[0].Text ) );
			case "propcalc.asset_ext": return SBDataValue.Text( AssetExt( args[0].Text ) );
			case "propcalc.asset_dir": return SBDataValue.Text( AssetDir( args[0].Text ) );
			case "propcalc.asset_kind": return SBDataValue.Text( AssetKind( args[0].Text ) );
			case "propcalc.asset_in_folder": return SBDataValue.Bool( InFolder( args[0].Text, args[1].Text ) );
			case "propcalc.asset_title": return SBDataValue.Text( AssetTitle( args[0].Text ) );
			case "propcalc.is_package": return SBDataValue.Bool( IsPackage( args[0].Text ) );

			case "propcalc.stack_count":
			{
				var span = SBBuildKit.ReadNonnegNum( args, 0 );
				var size = SBBuildKit.ReadPosNum( args, 1 );
				var gap = args.Count > 2 ? SBBuildKit.ReadNonnegNum( args, 2 ) : 0.0;
				if ( span + 1e-9 < size ) return SBBuildKit.IntVal( 0 );
				var step = size + gap;
				var raw = (span + gap + 1e-9) / step;
				if ( !double.IsFinite( raw ) || raw > SBBuildKit.MaxInteger ) throw new Exception( "Stack count out of range." );
				return SBBuildKit.IntVal( (long)Math.Floor( raw ) );
			}
			case "propcalc.even_spacing":
			{
				var span = SBBuildKit.ReadNonnegNum( args, 0 );
				var count = SBBuildKit.ReadRangeInt( args, 1, 2, SBBuildKit.MaxInteger );
				var itemSize = SBBuildKit.ReadNonnegNum( args, 2 );
				var occupied = count * itemSize;
				if ( !double.IsFinite( occupied ) || span + 1e-9 < occupied ) throw new Exception( "Span is smaller than total item size." );
				return SBBuildKit.NumVal( Math.Max( 0.0, (span - occupied) / (count - 1) ) );
			}
			case "propcalc.stair_fit":
			{
				var rise = SBBuildKit.ReadNonnegNum( args, 0 );
				var maxStep = SBBuildKit.ReadPosNum( args, 1 );
				if ( rise == 0.0 ) return SBBuildKit.IntVal( 0 );
				var raw = rise / maxStep;
				if ( !double.IsFinite( raw ) || raw > SBBuildKit.MaxInteger ) throw new Exception( "Step count out of range." );
				var steps = (long)Math.Ceiling( raw - 1e-9 );
				return SBBuildKit.IntVal( Math.Max( 1L, steps ) );
			}
			case "propcalc.ramp_pitch":
			{
				var run = SBBuildKit.ReadPosNum( args, 0 );
				var rise = SBBuildKit.ReadNum( args, 1 );
				return SBBuildKit.NumVal( SBSpatialKit.Degrees( Math.Atan2( rise, run ) ) );
			}
			case "propcalc.min_clearance":
			{
				SBBuildKit.ReadBox( args[0], out var aMin, out var aMax );
				SBBuildKit.ReadBox( args[1], out var bMin, out var bMax );
				var dx = Math.Max( 0.0, Math.Max( aMin.X - bMax.X, bMin.X - aMax.X ) );
				var dy = Math.Max( 0.0, Math.Max( aMin.Y - bMax.Y, bMin.Y - aMax.Y ) );
				var dz = Math.Max( 0.0, Math.Max( aMin.Z - bMax.Z, bMin.Z - aMax.Z ) );
				return SBBuildKit.NumVal( Math.Sqrt( dx * dx + dy * dy + dz * dz ) );
			}
			case "propcalc.overlap_depth":
			{
				SBBuildKit.ReadBox( args[0], out var aMin, out var aMax );
				SBBuildKit.ReadBox( args[1], out var bMin, out var bMax );
				var ox = Math.Min( aMax.X, bMax.X ) - Math.Max( aMin.X, bMin.X );
				var oy = Math.Min( aMax.Y, bMax.Y ) - Math.Max( aMin.Y, bMin.Y );
				var oz = Math.Min( aMax.Z, bMax.Z ) - Math.Max( aMin.Z, bMin.Z );
				if ( ox <= 0.0 || oy <= 0.0 || oz <= 0.0 ) return SBDataValue.Text( "0,0,0" );
				return SBDataValue.Text( SBGeometry.Point( ox, oy, oz ) );
			}
			case "propcalc.rotated_bounds":
			{
				var size = SBSpatialVector.Read( args[0] );
				if ( size.X <= 0 || size.Y <= 0 || size.Z <= 0 ) throw new Exception( "Prop size dimensions must be positive." );
				var angles = SBSpatialVector.Read( args[1] );
				var center = args.Count > 2 ? SBSpatialVector.Read( args[2] ) : new SBSpatialVector( 0, 0, 0 );
				SBBuildKit.Basis( angles, out var f, out var l, out var u );
				var hx = 0.5 * (Math.Abs( f.X ) * size.X + Math.Abs( l.X ) * size.Y + Math.Abs( u.X ) * size.Z);
				var hy = 0.5 * (Math.Abs( f.Y ) * size.X + Math.Abs( l.Y ) * size.Y + Math.Abs( u.Y ) * size.Z);
				var hz = 0.5 * (Math.Abs( f.Z ) * size.X + Math.Abs( l.Z ) * size.Y + Math.Abs( u.Z ) * size.Z);
				var minPt = SBGeometry.Point( center.X - hx, center.Y - hy, center.Z - hz );
				var maxPt = SBGeometry.Point( center.X + hx, center.Y + hy, center.Z + hz );
				return SBDataValue.Text( SBGeometry.Box( minPt, maxPt ) );
			}
			case "propcalc.footprint_area":
			{
				SBBuildKit.ReadBox( args[0], out var min, out var max );
				return SBBuildKit.NumVal( (max.X - min.X) * (max.Y - min.Y) );
			}
			case "propcalc.aspect_ratio":
			{
				SBBuildKit.ReadBox( args[0], out var min, out var max );
				var dx = max.X - min.X;
				var dy = max.Y - min.Y;
				var dz = max.Z - min.Z;
				var longest = Math.Max( dx, Math.Max( dy, dz ) );
				var shortest = Math.Min( dx, Math.Min( dy, dz ) );
				return SBBuildKit.NumVal( longest / shortest );
			}
			case "propcalc.fit_scale":
			{
				SBBuildKit.ReadBox( args[0], out var min, out var max );
				var target = SBBuildKit.ReadPosNum( args, 1 );
				var longest = Math.Max( max.X - min.X, Math.Max( max.Y - min.Y, max.Z - min.Z ) );
				return SBBuildKit.NumVal( target / longest );
			}
		}
		throw new Exception( "Unknown propcalc operation." );
	}

	static bool HasKnownAssetExt( string path )
	{
		var dot = path.LastIndexOf( '.' );
		if ( dot < 0 || dot == path.Length - 1 ) return false;
		var ext = path.Substring( dot + 1 );
		if ( ext.Length > 2 && ext.EndsWith( "_c", System.StringComparison.Ordinal ) )
			ext = ext.Substring( 0, ext.Length - 2 );
		switch ( ext )
		{
			case "vmdl":
			case "prefab":
			case "sent":
			case "vmat":
			case "vpcf":
			case "vsnd":
			case "vtex":
			case "vmap":
			case "shader":
			case "sound":
				return true;
		}
		return false;
	}

	static bool IsPackage( string ident )
	{
		return SBGameMapTarget.Valid( ident ) && !HasKnownAssetExt( ident );
	}

	static bool ValidAssetChars( string path )
	{
		for ( var i = 0; i < path.Length; i++ )
		{
			var c = path[i];
			if ( !(c >= 'a' && c <= 'z') && !(c >= '0' && c <= '9') && c != '-' && c != '_' && c != '.' && c != '/' && c != ' ' )
				return false;
		}
		return true;
	}

	static string CleanAsset( string raw )
	{
		if ( string.IsNullOrEmpty( raw ) || raw.Length > MaxAssetLength || SBLexer.HasIdentity( raw ) ) return "";
		var path = raw.Trim().Replace( '\\', '/' ).ToLowerInvariant();
		if ( path.Length == 0 || path.Length > MaxAssetLength ) return "";
		if ( IsPackage( path ) ) return path;
		if ( path.StartsWith( "/" ) || path.StartsWith( "." ) || path.EndsWith( "/" ) || path.EndsWith( "." )
			|| path.Contains( "//" ) || path.Contains( "/." ) || path.Contains( "./" ) || path.Contains( ".." ) ) return "";
		if ( !ValidAssetChars( path ) ) return "";
		var slash = path.LastIndexOf( '/' );
		var dot = path.LastIndexOf( '.' );
		if ( dot <= slash + 1 || dot == path.Length - 1 ) return "";
		if ( path.Length - dot > 3 && path.EndsWith( "_c", System.StringComparison.Ordinal ) )
			path = path.Substring( 0, path.Length - 2 );
		return path;
	}

	static string CleanFolder( string raw )
	{
		if ( string.IsNullOrEmpty( raw ) || raw.Length > MaxAssetLength || SBLexer.HasIdentity( raw ) ) return "";
		var folder = raw.Trim().Replace( '\\', '/' ).ToLowerInvariant();
		var end = folder.Length;
		while ( end > 0 && folder[end - 1] == '/' ) end--;
		if ( end != folder.Length ) folder = folder.Substring( 0, end );
		if ( folder.Length == 0 || folder.Length > MaxAssetLength ) return "";
		if ( folder.StartsWith( "/" ) || folder.StartsWith( "." ) || folder.Contains( "//" ) || folder.Contains( "/." )
			|| folder.Contains( "./" ) || folder.Contains( ".." ) || !ValidAssetChars( folder ) ) return "";
		return folder;
	}

	static string AssetName( string raw )
	{
		var clean = CleanAsset( raw );
		if ( clean == "" ) return "";
		if ( IsPackage( clean ) ) return clean.Substring( clean.IndexOf( '.' ) + 1 );
		var slash = clean.LastIndexOf( '/' );
		var dot = clean.LastIndexOf( '.' );
		var start = slash + 1;
		return dot <= start ? "" : clean.Substring( start, dot - start );
	}

	static string AssetExt( string raw )
	{
		var clean = CleanAsset( raw );
		if ( clean == "" || IsPackage( clean ) ) return "";
		var dot = clean.LastIndexOf( '.' );
		return dot < 0 ? "" : clean.Substring( dot + 1 );
	}

	static string AssetDir( string raw )
	{
		var clean = CleanAsset( raw );
		if ( clean == "" || IsPackage( clean ) ) return "";
		var slash = clean.LastIndexOf( '/' );
		return slash < 0 ? "" : clean.Substring( 0, slash );
	}

	static string AssetKind( string raw )
	{
		var clean = CleanAsset( raw );
		if ( clean == "" ) return "";
		if ( IsPackage( clean ) ) return "package";
		var ext = clean.Substring( clean.LastIndexOf( '.' ) + 1 );
		if ( ext == "vmdl" ) return "model";
		if ( ext == "prefab" ) return "prefab";
		if ( ext == "sent" ) return "entity";
		return "other";
	}

	static bool InFolder( string rawPath, string rawFolder )
	{
		var clean = CleanAsset( rawPath );
		if ( clean == "" || IsPackage( clean ) ) return false;
		var folder = CleanFolder( rawFolder );
		if ( folder == "" ) return false;
		return clean.StartsWith( folder + "/", System.StringComparison.Ordinal );
	}

	static string AssetTitle( string raw )
	{
		var stem = AssetName( raw );
		if ( stem == "" ) return "";
		var builder = new StringBuilder( Math.Min( stem.Length, MaxTitleLength ) );
		var newWord = true;
		for ( var i = 0; i < stem.Length && builder.Length < MaxTitleLength; i++ )
		{
			var c = stem[i];
			if ( c == '_' || c == '-' || c == ' ' )
			{
				if ( builder.Length > 0 && !newWord )
				{
					builder.Append( ' ' );
					newWord = true;
				}
				continue;
			}
			if ( newWord && c >= 'a' && c <= 'z' ) c = (char)(c - 'a' + 'A');
			builder.Append( c );
			newWord = false;
		}
		return builder.ToString().TrimEnd();
	}
}
