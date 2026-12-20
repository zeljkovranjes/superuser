/// <summary>Bound concurrency and coalesce by guarded URL. The engine caches the texture; we retain only live waiters.</summary>
public sealed class SBChatTrayMedia
{
	static readonly Dictionary<string, SBChatTrayMedia> Flying = new Dictionary<string, SBChatTrayMedia>();
	static readonly float[] Next = new float[1];
	List<SBChatTrayTile> _tiles = new List<SBChatTrayTile>();

	public static bool Start( SBChatTrayTile tile )
	{
		var safe = tile.GuardedUrl;
		if ( safe == "" ) { tile.Receive( null, false ); return true; }
		if ( Flying.ContainsKey( safe ) )
		{
			Flying[safe]._tiles.Add( tile );
			return true;
		}
		if ( Flying.Count >= 3 || RealTime.Now < Next[0] ) return false;
		Next[0] = RealTime.Now + 0.2f;
		var flight = new SBChatTrayMedia();
		Flying[safe] = flight;
		flight._tiles.Add( tile );
		flight.Load( safe );
		return true;
	}

	public static void Forget( SBChatTrayTile tile )
	{
		var safe = tile.GuardedUrl;
		if ( Flying.ContainsKey( safe ) ) Flying[safe]._tiles.Remove( tile );
	}

	async Task Load( string safe )
	{
		Texture texture = null;
		var oversize = false;
		try
		{
			var result = await Texture.LoadAsync( safe );
			if ( result.IsValid() && !result.IsError && _tiles.Count > 0 )
			{
				if ( result.Width == SuperuserRemoteFrame.Width && result.Height == 1 ) oversize = TooLarge( result );
				else if ( result.Width > 2048 || result.Height > 2048 ) oversize = true;
				else texture = result;
			}
		}
		catch ( Exception )
		{
			// A failed web texture or malformed error envelope gets the same private fallback, never a direct load.
			texture = null;
		}
		Flying.Remove( safe );
		foreach ( var tile in _tiles )
			if ( tile.IsValid && !tile.IsDeleting ) tile.Receive( texture, oversize );
	}

	// Only error responses need readback. The worker reserves a single 256px RGB row for the standard packed JSON.
	static bool TooLarge( Texture texture )
	{
		var pixels = texture.GetPixels( 0 );
		if ( pixels is null || pixels.Length != SuperuserRemoteFrame.Width ) return false;
		var bytes = new byte[pixels.Length * 3];
		for ( int i = 0; i < pixels.Length; i++ )
		{
			Color32 pixel = pixels[i];
			bytes[i * 3] = pixel.r;
			bytes[i * 3 + 1] = pixel.g;
			bytes[i * 3 + 2] = pixel.b;
		}
		var json = SuperuserRemoteFrame.Unframe( bytes, new SuperuserRemoteText() );
		if ( json is null ) return false;
		var error = SuperuserJson.Parse( json );
		return error.ContainsKey( "code" ) && SuperuserJson.Text( error, "code", 64, "Media" ) == "too_large";
	}
}
