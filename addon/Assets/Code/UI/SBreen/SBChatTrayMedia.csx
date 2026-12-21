/// <summary>Bound concurrency and coalesce by guarded URL. The engine caches the texture; we retain only live waiters.</summary>
public sealed class SBChatTrayMedia
{
	static readonly Dictionary<string, SBChatTrayMedia> Flying = new Dictionary<string, SBChatTrayMedia>();
	static readonly float[] Next = new float[1];
	Texture _texture;
	Dictionary<Sandbox.UI.Panel, System.Action<Texture, bool>> _tiles = new Dictionary<Sandbox.UI.Panel, System.Action<Texture, bool>>();

	public static bool Start( Sandbox.UI.Panel tile, string safe, System.Action<Texture, bool> receive )
	{
		if ( safe == "" ) { receive( null, false ); return true; }
		if ( Flying.ContainsKey( safe ) )
		{
			Flying[safe]._tiles[tile] = receive;
			return true;
		}
		if ( Flying.Count >= 3 || RealTime.Now < Next[0] ) return false;
		Next[0] = RealTime.Now + 0.2f;
		var flight = new SBChatTrayMedia();
		Flying[safe] = flight;
		flight._tiles[tile] = receive;
		// As with the signed registry transport, the engine loads in the background.
		// Breen cannot resume an await inside an exception handler.
		try { flight._texture = Texture.Load( safe ); }
		catch ( Exception )
		{
			Flying.Remove( safe );
			receive( null, false );
		}
		return true;
	}

	public static void Forget( Sandbox.UI.Panel tile, string safe )
	{
		if ( !Flying.ContainsKey( safe ) ) return;
		var flight = Flying[safe];
		flight._tiles.Remove( tile );
		if ( flight._tiles.Count == 0 ) Flying.Remove( safe );
	}

	// Called only by pending tiles. The first to see completion wakes all waiters for this URL.
	public static void Poll( string safe )
	{
		if ( !Flying.ContainsKey( safe ) ) return;
		var flight = Flying[safe];
		var result = flight._texture;
		if ( result.IsValid() && !result.IsLoaded ) return;
		Flying.Remove( safe );
		Texture texture = null;
		var oversize = false;
		if ( result.IsValid() && !result.IsError )
		{
			if ( result.Width == SuperuserRemoteFrame.Width && result.Height == 1 )
			{
				// Never interpret a malformed proxy error as an image.
				try { oversize = TooLarge( result ); }
				catch ( Exception ) { oversize = false; }
			}
			else if ( result.Width > 2048 || result.Height > 2048 ) oversize = true;
			else texture = result;
		}
		foreach ( var tile in flight._tiles.Keys )
			if ( tile.IsValid && !tile.IsDeleting ) flight._tiles[tile]( texture, oversize );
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
