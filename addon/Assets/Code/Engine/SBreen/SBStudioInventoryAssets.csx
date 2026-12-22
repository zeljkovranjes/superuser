/// <summary>Walk mounted public game assets only while requested. Keep a cursor across searches and frames.</summary>
public sealed class SBStudioInventoryAssets
{
	public List<string> Names = new List<string>();
	List<string> _folders = new List<string>();
	HashSet<string> _known = new HashSet<string>();
	List<string> _paths;
	string _suffix;
	string _folder;
	int _index;
	int _file;
	bool _loose;

	public SBStudioInventoryAssets( string group )
	{
		_suffix = group == "game.sounds" ? ".sound" : group == "game.models" ? ".vmdl" : ".vmat";
		var root = group.Substring( 5 );
		_folders.Add( root );
		if ( group == "game.sounds" ) return;
		// Game assets need not be under the conventional folder. Never recursively scan the entire mount.
		_folders.Add( "" );
		foreach ( var folder in FileSystem.Mounted.FindDirectory( "", "*", false ).Take( 512 ) )
			if ( folder != root ) _folders.Add( folder );
	}

	public bool Advance()
	{
		var stop = DateTime.UtcNow.Ticks + 12000;
		for ( int step = 0; step < 512 && Names.Count < SBStudioInventoryPage.Maximum; step++ )
		{
			if ( _paths is null || _file >= _paths.Count )
			{
				if ( _index >= _folders.Count ) return true;
				_folder = _folders[_index];
				var glob = "*" + _suffix + (_loose ? "" : "_c");
				_paths = FileSystem.Mounted.FindFile( _folder, glob, _folder != "" ).Take( SBStudioInventoryPage.Maximum ).ToList();
				if ( _folder != "" ) _folder += "/";
				_file = 0;
				if ( _loose ) _index++;
				_loose = !_loose;
			}
			else
			{
				var path = (_folder + _paths[_file++]).ToLowerInvariant();
				if ( path.EndsWith( "_c" ) ) path = path.Substring( 0, path.Length - 2 );
				if ( path.Length <= 256 && path.EndsWith( _suffix ) && !path.Contains( ".." ) && !path.Contains( ':' )
					&& (_suffix != ".sound" || SoundPath( path )) && _known.Add( path ) ) Names.Add( path );
			}
			if ( DateTime.UtcNow.Ticks >= stop ) return false;
		}
		return Names.Count >= SBStudioInventoryPage.Maximum;
	}

	public static bool SoundPath( string path )
	{
		if ( path.Length > 160 || !path.StartsWith( "sounds/" ) || !path.EndsWith( ".sound" ) || path.Contains( ".." ) || path.Contains( "//" ) ) return false;
		foreach ( var c in path ) if ( !(c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '_' || c == '-' || c == '.' || c == '/') ) return false;
		return true;
	}
}
