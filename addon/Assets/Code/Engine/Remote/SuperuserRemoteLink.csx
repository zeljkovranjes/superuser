/// <summary>
/// The line to a storage service (after Picasso's cloud link). Scripts can't make HTTP requests, but
/// <c>Texture.Load( url )</c> makes the engine GET the address and decode the PNG it answers: a request is an address
/// (a fresh nonce each, the engine caches an address for ten minutes), the answer the picture's pixels.
/// - One started a frame, within the <see cref="SuperuserRemoteBudget"/> it shares with the server's other links; a
///   request not answered in <see cref="TimeoutSeconds"/> got nothing.
/// - Authenticated requests use HMAC with the access key, which never goes into the address. That frame does nothing else
///   heavy. Taking a loaded answer's pixels is alone in its frame too, and its bytes are copied over the next frames
///   (<see cref="ReadAFrame"/> a frame). A picture that isn't 256 wide, or is taller than the largest answer needs, is
///   no answer and is never decoded. Every texture is disposed.
/// - Answers wait in order for <see cref="Next"/>: the link keeps no callback, so an answer that arrives after a script
///   reload still reaches the current code. Retries and backoff are the sync's.
/// Nothing is allocated in a frame with nothing to do.
/// </summary>
public sealed class SuperuserRemoteLink
{
	const double TimeoutSeconds = 20.0;
	const int ReadAFrame = 32001;
	const long TicksAt1970 = 621355968000000000L;

	string _url;
	byte[] _key;
	SuperuserRemoteHash _hash = new SuperuserRemoteHash();
	SuperuserRemoteNativeText _text = new SuperuserRemoteNativeText();
	SuperuserRemoteBudget _budget;
	int _member;
	List<SuperuserRemoteFlight> _waiting = new List<SuperuserRemoteFlight>();
	List<SuperuserRemoteFlight> _flying = new List<SuperuserRemoteFlight>();
	SuperuserRemoteFlight _reading;
	List<SuperuserRemoteRequest> _heard = new List<SuperuserRemoteRequest>();
	int _heardRead;

	/// <summary>All links sign requests except the public Registry catalog, which passes a null key.</summary>
	public SuperuserRemoteLink( string url, byte[] key, SuperuserRemoteBudget budget )
	{
		_url = url;
		_key = key;
		_budget = budget;
		_member = budget.Join();
	}

	/// <summary>Milliseconds the last signing took, and the frames and milliseconds of the last answer read (for measuring).</summary>
	public double LastSignMs { get; private set; }
	public int LastReadFrames { get; private set; }
	public double LastReadMs { get; private set; }
	public int LastReadBytes { get; private set; }
	/// <summary>The same for the largest answer read so far.</summary>
	public int LargestReadBytes { get; private set; }
	public int LargestReadFrames { get; private set; }
	public double LargestReadMs { get; private set; }

	public int Busy => _waiting.Count + _flying.Count + (_reading is null ? 0 : 1);

	public void Send( SuperuserRemoteRequest request )
	{
		var flight = new SuperuserRemoteFlight();
		flight.Request = request;
		_waiting.Add( flight );
	}

	/// <summary>The next answered request (its <see cref="SuperuserRemoteRequest.Answer"/> set, "" when nothing came), oldest first; null when none.</summary>
	public SuperuserRemoteRequest Next()
	{
		if ( _heardRead >= _heard.Count ) return null;
		var request = _heard[_heardRead++];
		if ( _heardRead >= _heard.Count )
		{
			_heard.Clear();
			_heardRead = 0;
		}
		return request;
	}

	void Heard( SuperuserRemoteFlight flight, string text )
	{
		flight.Request.Answer = text ?? "";
		flight.Pixels = null;
		flight.Data = null;
		_heard.Add( flight.Request );
	}

	public void Tick( double now )
	{
		if ( _waiting.Count == 0 && _flying.Count == 0 && _reading is null ) return;
		var busy = _reading is not null;
		if ( busy ) ReadSome();
		for ( var i = _flying.Count - 1; i >= 0; i-- )
		{
			var flight = _flying[i];
			var texture = flight.Texture;
			var loaded = texture.IsValid() && texture.IsLoaded;
			if ( !loaded && texture.IsValid() && now - flight.Started <= TimeoutSeconds ) continue;
			var answered = loaded && SuperuserRemoteFrame.Fits( texture.Width, texture.Height );
			if ( answered && busy ) continue;
			_flying.RemoveAt( i );
			_budget.End();
			if ( answered ) busy = true;
			var begun = answered && Begin( flight );
			if ( begun ) flight.Request.LatencyMs = (int)Math.Round( (now - flight.Started) * 1000.0 );
			if ( texture.IsValid() ) texture.Dispose();
			flight.Texture = null;
			if ( !begun ) Heard( flight, "" );
		}
		if ( busy || _waiting.Count == 0 || !_budget.Start( _member, now ) ) return;
		var next = _waiting[0];
		_waiting.RemoveAt( 0 );
		Start( next, now );
	}

	// Takes the answer's pixels and checks its framed length before anything is allocated for it
	bool Begin( SuperuserRemoteFlight flight )
	{
		var started = DateTime.UtcNow.Ticks;
		var pixels = flight.Texture.GetPixels( 0 );
		if ( pixels is null || pixels.Length < 2 ) return false;
		Color32 first = pixels[0];
		Color32 second = pixels[1];
		var length = SuperuserRemoteFrame.Length( first.r, first.g, first.b, second.r, pixels.Length );
		if ( length < 0 ) return false;
		flight.Pixels = pixels;
		flight.Data = new byte[(int)(4 + length)];
		flight.Copied = 0;
		flight.Frames = 1;
		flight.ReadTicks = DateTime.UtcNow.Ticks - started;
		_reading = flight;
		return true;
	}

	// Copies up to ReadAFrame bytes of the answer from its pixels; once whole, decodes it (native) and hands it over
	void ReadSome()
	{
		var started = DateTime.UtcNow.Ticks;
		var flight = _reading;
		var data = flight.Data;
		var copied = Copy( flight.Pixels, data, flight.Copied, Math.Min( data.Length, flight.Copied + ReadAFrame ) );
		flight.Copied = copied;
		flight.Frames++;
		if ( copied < data.Length )
		{
			flight.ReadTicks += DateTime.UtcNow.Ticks - started;
			return;
		}
		_reading = null;
		var text = _text.FromUtf8( data, 4, data.Length - 4 );
		flight.ReadTicks += DateTime.UtcNow.Ticks - started;
		LastReadFrames = flight.Frames;
		LastReadMs = flight.ReadTicks / 10000.0;
		LastReadBytes = data.Length;
		if ( data.Length > LargestReadBytes )
		{
			LargestReadBytes = data.Length;
			LargestReadFrames = flight.Frames;
			LargestReadMs = LastReadMs;
		}
		Heard( flight, text );
	}

	// Red, green and blue of whole pixels, from byte `from` up to `to` (from stays a multiple of 3)
	static int Copy( Color32[] pixels, byte[] data, int from, int to )
	{
		try { } catch ( Exception ) when ( SuperuserRemoteHash.Never ) { }
		var at = from;
		while ( at < to )
		{
			Color32 pixel = pixels[at / 3];
			data[at++] = pixel.r;
			if ( at < data.Length ) data[at++] = pixel.g;
			if ( at < data.Length ) data[at++] = pixel.b;
		}
		return at;
	}

	void Start( SuperuserRemoteFlight flight, double now )
	{
		var request = flight.Request;
		var signing = DateTime.UtcNow.Ticks;
		var time = (DateTime.UtcNow.Ticks - TicksAt1970) / 10000;
		var nonce = Guid.NewGuid().ToString( "N" );
		var query = _key is null ? request.Query + "&n=" + nonce : _hash.Signed( _text, _key, request.Op, request.Query, nonce, time );
		LastSignMs = (DateTime.UtcNow.Ticks - signing) / 10000.0;
		flight.Started = now;
		Texture texture = null;
		try
		{
			texture = Texture.Load( _url + "/v1/" + request.Op + "?" + query );
		}
		catch ( Exception )
		{
			texture = null;
		}
		if ( texture is null )
		{
			_budget.End();
			Heard( flight, "" );
			return;
		}
		flight.Texture = texture;
		_flying.Add( flight );
	}

	/// <summary>Drops everything waiting, on its way or being read (disposing their textures). Nothing is heard.</summary>
	public void Clear()
	{
		for ( var i = 0; i < _flying.Count; i++ )
		{
			var texture = _flying[i].Texture;
			if ( texture is not null && texture.IsValid() ) texture.Dispose();
			_budget.End();
		}
		_flying.Clear();
		_waiting.Clear();
		_reading = null;
		_heard.Clear();
		_heardRead = 0;
	}
}
