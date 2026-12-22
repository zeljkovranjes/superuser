/// <summary>
/// Which mounted script file holds which addon class, and which Workshop item that file came from. The engine answers
/// only by path, so the files are read a few a frame, once after a start or a script reload, and only for their class
/// names. Files of Superuser's own package are skipped; one of its own files that another addon replaced is reported.
/// </summary>
public sealed class SuperuserAddonScan
{
	public const string Base = "SuperuserModule";
	const string OwnFile = "code/engine/superuser.csx";
	const int FilesPerStep = 24;
	const int PathsPerStep = 48;

	List<string> _files;
	List<string> _own;
	string _ownRoot = "";
	int _next;
	int _nextOwn;
	List<string> _twice = new List<string>();
	Dictionary<string, string> _paths = new Dictionary<string, string>();
	Dictionary<string, string> _packages = new Dictionary<string, string>();
	Dictionary<string, int> _apis = new Dictionary<string, int>();
	Dictionary<string, List<string>> _protects = new Dictionary<string, List<string>>();

	/// <summary>The class names found, in file order.</summary>
	public List<string> Types { get; private set; } = new List<string>();

	/// <summary>Superuser's files that come from another addon.</summary>
	public List<string> Replaced { get; private set; } = new List<string>();
	public bool Done { get; private set; }

	/// <summary>One step. True once every file was looked at.</summary>
	public bool Step()
	{
		if ( Done ) return true;
		if ( _files is null )
		{
			_files = FileSystem.Mounted.FindFile( "/", "*.csx", true ).ToList();
			_own = SuperuserFiles.Paths.Split( '\n' ).ToList();
			foreach ( var file in _files )
				if ( Plain( file ).ToLowerInvariant() == OwnFile ) _ownRoot = Root( file );
			return false;
		}
		var end = Math.Min( _files.Count, _next + FilesPerStep );
		while ( _next < end )
		{
			// A file that names the base class is read word by word: one of those a frame
			if ( Read( _files[_next++] ) ) return false;
		}
		if ( _next < _files.Count ) return false;
		var last = Math.Min( _own.Count, _nextOwn + PathsPerStep );
		for ( ; _nextOwn < last; _nextOwn++ )
		{
			var root = Root( "code/" + _own[_nextOwn] + ".csx" );
			if ( _ownRoot != "" && root != "" && root != _ownRoot ) Replaced.Add( "code/" + _own[_nextOwn] + ".csx" );
		}
		if ( _nextOwn < _own.Count ) return false;
		Done = true;
		return true;
	}

	bool Read( string file )
	{
		var root = Root( file );
		if ( root == _ownRoot ) return false;
		string source;
		try { source = FileSystem.Mounted.ReadAllText( file ); }
		catch ( Exception ) { return false; }
		var types = SuperuserAddonSource.Derived( source, Base );
		foreach ( var type in types )
		{
			if ( Types.Contains( type ) )
			{
				// Two files hold this class and the engine doesn't say which one runs: its package can't be told
				_twice.Add( type );
				continue;
			}
			Types.Add( type );
			_paths[type] = Plain( file );
			_packages[type] = SuperuserAddonSource.Workshop( FileSystem.Mounted.GetFullPath( file ) );
			_apis[type] = SuperuserAddonSource.Api( source );
			_protects[type] = SuperuserAddonSource.Protects( source );
		}
		return types.Count > 0;
	}

	static string Root( string file )
	{
		try { return SuperuserAddonSource.Root( FileSystem.Mounted.GetFullPath( file ), file ); }
		catch ( Exception ) { return ""; }
	}

	static string Plain( string file )
	{
		var path = file.Replace( '\\', '/' );
		return path.StartsWith( "/" ) ? path.Substring( 1 ) : path;
	}

	public string Path( string type ) => _paths.ContainsKey( type ) ? _paths[type] : "";
	public string Package( string type ) => _packages.ContainsKey( type ) && !_twice.Contains( type ) ? _packages[type] : "";

	/// <summary>The events it can stop things in; null when it can't be told.</summary>
	public List<string> Protects( string type ) => _protects.ContainsKey( type ) && !_twice.Contains( type ) ? _protects[type] : null;

	/// <summary>The API its source asks for; 0 when it couldn't be read.</summary>
	public int Api( string type ) => _apis.ContainsKey( type ) ? _apis[type] : 0;

	/// <summary>Why s&amp;box didn't load the class, for the Modules list.</summary>
	public string Why( string type )
	{
		var version = Api( type ) == 0 ? null : SuperuserAddonRules.Version( Api( type ) );
		if ( version is not null ) return version;
		var path = Path( type );
		foreach ( var diagnostic in Game.Scripting.Diagnostics )
		{
			if ( diagnostic.FilePath is null || !diagnostic.FilePath.ToLowerInvariant().EndsWith( path.ToLowerInvariant() ) ) continue;
			var message = diagnostic.Message ?? "";
			return $"s&box didn't load {path}: {(message.Length > 160 ? message.Substring( 0, 160 ) + "…" : message)}";
		}
		return $"s&box didn't load {path}. It may use something this Superuser doesn't have; the server console says what.";
	}
}
