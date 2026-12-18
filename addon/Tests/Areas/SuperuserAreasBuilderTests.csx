/// <summary>Areas drawn in the builder: per-map files, older files on every map, clicked outlines and the limits.</summary>
public static class SuperuserAreasBuilderTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		Clicked( failures );
		Aiming( failures );
		MapFiles( failures );
		OlderFile( failures );
		Limits( failures );
		return failures;
	}

	// A square clicked on a floor at z 100: 8 below and 256 above by default
	static SuperuserAreaVolume Square( string name )
	{
		var draft = SuperuserAreaVolume.Draft( name );
		draft.Add( 0f, 0f, 100f );
		draft.Add( 400f, 0f, 104f );
		draft.Add( 400f, 400f, 100f );
		draft.Add( 0f, 400f, 100f );
		return draft;
	}

	static void Aiming( List<string> failures )
	{
		var saved = Square( "spawn" );
		var draft = saved.Editable();
		Check( failures, "preview a ceiling above the highest corner", draft.AimedHeight( 191.8f ) == 88 && draft.Ceiling == 360f );
		Check( failures, "aim does not flatten a sloping floor", draft.AimTop( 191.8f ) is null && draft.Height == 88 && draft.Ceiling == 192f
			&& draft.Floor == 92f && draft.Count == 4 && draft.Ground( 1 ) == 104f && draft.PointX( 1 ) == 400f );
		Check( failures, "cancelling a height edit keeps the saved area", saved.Contains( 200f, 200f, 250f ) && !draft.Contains( 200f, 200f, 250f ) );
		var again = SuperuserAreasSet.Clone( draft ).Editable();
		Check( failures, "set the top again after saving", again.Ceiling == 192f && again.AimTop( 400f ) is null && again.Ceiling == 400f && again.Ground( 0 ) == 100f );
		Check( failures, "floor and sky aim clamp to the supported heights", again.AimTop( -500f ) is null && again.Ceiling == 120f
			&& again.AimTop( 40000f ) is null && again.Height == SuperuserAreaVolume.MaxHeight );
		Check( failures, "invalid aim cannot poison a valid outline", again.AimTop( float.NaN ) is not null && again.Height == SuperuserAreaVolume.MaxHeight );
		again.Undo();
		again.Undo();
		Check( failures, "a floor must close before setting height", again.AimTop( 200f ) is not null && again.Count == 2 );
		var old = SuperuserAreaVolume.Parse( "old", "box -32 -64 -10 32 64 96" ).Editable();
		Check( failures, "an older box can change height without redrawing", old.AimTop( 82f ) is null && old.Floor == -10f && old.Ceiling == 82f
			&& old.Contains( 31f, 63f, 81f ) && !old.Contains( 33f, 63f, 81f ) );
	}

	static void Clicked( List<string> failures )
	{
		var draft = SuperuserAreaVolume.Draft( "spawn" );
		draft.Add( 0f, 0f, 100f );
		draft.Add( 400f, 0f, 100f );
		Check( failures, "two points can't be saved", draft.Problem() is not null );
		draft.Add( 400f, 400f, 100f );
		Check( failures, "three points can", draft.Problem() is null );
		draft.Undo();
		Check( failures, "undo takes the last point off", draft.Count == 2 && draft.Problem() is not null );
		var square = Square( "spawn" );
		Check( failures, "floor and ceiling follow the corners", square.Floor == 92f && square.Ceiling == 360f );
		Check( failures, "inside the outline", square.Contains( 200f, 200f, 150f ) && square.Contains( 1f, 399f, 93f ) );
		Check( failures, "outside the outline, below the floor or above the ceiling",
			!square.Contains( 500f, 200f, 150f ) && !square.Contains( 200f, 200f, 90f ) && !square.Contains( 200f, 200f, 361f ) );
		var bow = SuperuserAreaVolume.Draft( "bow" );
		bow.Add( 0f, 0f, 0f );
		bow.Add( 400f, 400f, 0f );
		bow.Add( 400f, 0f, 0f );
		bow.Add( 0f, 400f, 0f );
		Check( failures, "an outline crossing itself can't be saved", bow.Problem() is not null );
		Check( failures, "options set height, depth and colour", square.Options( "#ff6483 512 0" ) is null && square.Colour == "#FF6483" && square.Floor == 100f && square.Ceiling == 616f );
		Check( failures, "bad options change nothing", square.Options( "#ff6483 8" ) is not null && square.Ceiling == 616f );
		square.NextColour();
		Check( failures, "the colour key cycles the palette", square.Colour == "#FFAB48" );
	}

	static void MapFiles( List<string> failures )
	{
		var square = Square( "spawn" );
		square.Message = "Welcome to spawn";
		var text = SuperuserAreasSet.PackMap( "maps/flatgrass", new List<SuperuserAreaVolume> { square }, false );
		var read = SuperuserAreasSet.ReadMap( text, "maps/flatgrass" );
		var back = read.Count == 1 ? read[0] : null;
		Check( failures, "a map file round-trips", back is not null && back.Name == "spawn" && back.Message == "Welcome to spawn"
			&& back.Count == 4 && back.Ground( 1 ) == 104f && back.Height == 256 && back.Depth == 8 && back.Contains( 200f, 200f, 150f ) && !back.Contains( 500f, 200f, 150f ) );
		var again = back is null ? null : back.Editable();
		Check( failures, "editing a saved area starts from its shape", again is not null && again.Count == 4 && again.Floor == 92f && again.Ceiling == 360f && again.Message == "Welcome to spawn" );
		Check( failures, "each map has its own file", SuperuserAreasSet.MapFile( "maps/flatgrass" ) != SuperuserAreasSet.MapFile( "maps/construct" )
			&& SuperuserAreasSet.MapFile( "maps/flatgrass" ).StartsWith( "areas.map_" ) );
		Check( failures, "another map's file is refused", Throws( () => { SuperuserAreasSet.ReadMap( text, "maps/construct" ); } ) );
		Check( failures, "no file means no areas", SuperuserAreasSet.ReadMap( null, "maps/flatgrass" ).Count == 0 );
		var draft = SuperuserAreaVolume.ReadDraft( SuperuserJson.Parse( SuperuserAreaVolume.Draft( "new" ).Write().ToJsonString() ) );
		Check( failures, "an empty draft travels to its editor", draft.Count == 0 && !draft.IsBox );
	}

	// A file written by older versions: no map, no colour, a typed box and a typed polygon
	static void OlderFile( List<string> failures )
	{
		var old = "{\"volumes\":[{\"name\":\"Lobby\",\"box\":true,\"minx\":-100,\"miny\":-100,\"minz\":0,\"maxx\":100,\"maxy\":100,\"maxz\":200,\"message\":\"Please be nice\"},"
			+ "{\"name\":\"court\",\"box\":false,\"minx\":0,\"miny\":0,\"minz\":-10,\"maxx\":40,\"maxy\":40,\"maxz\":50,\"message\":\"Court\",\"points\":[0,0,40,0,0,40]}]}";
		var set = new SuperuserAreasSet();
		set.UseLegacy( SuperuserAreasSet.ReadLegacy( old ) );
		foreach ( var map in new[] { "maps/flatgrass", "maps/construct", "" } )
		{
			set.UseMap( map, new List<SuperuserAreaVolume>(), false );
			var lobby = set.Winner( -1, 0f, 0f, 100f );
			var court = set.Winner( -1, 5f, 5f, 0f );
			var beside = set.Winner( -1, 35f, 35f, 0f );
			Check( failures, "the older file applies on " + map, lobby is not null && lobby.Name == "Lobby" && lobby.Message == "Please be nice"
				&& court is not null && court.Name == "court" && beside is not null && beside.Name == "Lobby" && set.Winner( -1, 0f, 0f, 300f ) is null );
		}
		// The smaller area wins where they overlap: the 200-unit lobby over the 400-unit square drawn on the map
		var square = Square( "spawn" );
		square.Message = "Spawn";
		set.UseMap( "maps/flatgrass", new List<SuperuserAreaVolume> { square }, false );
		var over = set.Winner( -1, 50f, 50f, 150f );
		var outside = set.Winner( -1, 300f, 300f, 150f );
		Check( failures, "the smaller area wins, the map's elsewhere", over is not null && over.Name == "Lobby" && outside is not null && outside.Name == "spawn" );
		var again = SuperuserAreasSet.ReadLegacy( SuperuserAreasSet.PackLegacy( set.Legacy ) );
		Check( failures, "the older file is written back in its format", again.Count == 2 && again[0].IsBox && again[0].Contains( 0f, 0f, 100f ) && !again[1].IsBox );
		var lobbyEdit = set.Named( "Lobby" ).Editable();
		Check( failures, "an older box edits as its four corners", lobbyEdit.Count == 4 && lobbyEdit.Floor == 0f && lobbyEdit.Ceiling == 200f && lobbyEdit.Contains( 0f, 0f, 100f ) );
		var moved = SuperuserAreasSet.Replace( set.Legacy, "Lobby", lobbyEdit, false );
		var kept = SuperuserAreasSet.Replace( set.Legacy, "Lobby", lobbyEdit, true );
		Check( failures, "a saved edit goes last, a message change keeps its place", moved[1].Name == "Lobby" && kept[0].Name == "Lobby" && moved.Count == 2 );
		Check( failures, "names offered are lowercase keys", string.Join( ",", set.Names() ) == "court,spawn" );
	}

	static void Limits( List<string> failures )
	{
		Check( failures, "builder names", SuperuserAreaVolume.NameProblem( "spawn-2" ) is null && SuperuserAreaVolume.NameProblem( "" ) is not null
			&& SuperuserAreaVolume.NameProblem( "Spawn" ) is not null && SuperuserAreaVolume.NameProblem( "my spawn" ) is not null
			&& SuperuserAreaVolume.NameProblem( new string( 'a', 64 ) ) is null && SuperuserAreaVolume.NameProblem( new string( 'a', 65 ) ) is not null );
		Check( failures, "messages up to 200 characters", SuperuserAreaVolume.MessageProblem( new string( 'm', 200 ) ) is null
			&& SuperuserAreaVolume.MessageProblem( new string( 'm', 201 ) ) is not null );
		Check( failures, "typed names and messages keep their limits", Throws( () => { SuperuserAreaVolume.Parse( new string( 'a', 65 ), "box 0 0 0 1 1 1" ); } )
			&& Throws( () => { SuperuserAreaVolume.Parse( "a", "box 0 0 0 1 1 1 " + new string( 'm', 201 ) ); } ) );
		var square = Square( "spawn" );
		Check( failures, "height and depth bounds", square.Options( "15" ) is not null && square.Options( "16385" ) is not null
			&& square.Options( "16 16385" ) is not null && square.Options( "16384 0" ) is null && square.Options( "1 2 3 4" ) is not null );
		var full = SuperuserAreaVolume.Draft( "full" );
		for ( var i = 0; i < SuperuserAreaVolume.MaxPoints; i++ ) full.Add( (float)i, (float)(i * i), 0f );
		Check( failures, "at most 64 points", full.Count == 64 && full.Add( 1f, 1f, 1f ) is not null && full.Count == 64 );
	}

	static bool Throws( System.Action action )
	{
		try
		{
			action();
			return false;
		}
		catch ( Exception )
		{
			return true;
		}
	}

	static void Check( List<string> failures, string what, bool ok )
	{
		if ( !ok ) failures.Add( "Areas builder: " + what );
	}
}
