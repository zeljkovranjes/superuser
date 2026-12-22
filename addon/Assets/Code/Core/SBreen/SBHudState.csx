/// <summary>Two transient message slots and a small set of live badges. Merge opt-ins; a module can only release its own.</summary>
public sealed class SBHudState
{
	public const int MostBadges = 16;
	public SBHudPacket Notice;
	public SBHudPacket Banner;
	public List<SBHudPacket> Badges = new List<SBHudPacket>();
	Dictionary<string, int> _options = new Dictionary<string, int>();
	public int Options { get; private set; }
	public bool Names => (Options & 8) != 0;
	public bool Empty => Options == 0 && Notice is null && Banner is null && Badges.Count == 0;
	double _next = double.MaxValue;

	public void Apply( SBHudPacket packet, double now )
	{
		var id = packet.Module;
		if ( packet.Seconds > 0 )
		{
			packet.Until = now + packet.Seconds;
			_next = Math.Min( _next, packet.Until );
			if ( packet.Kind == "notify" ) Notice = packet;
			else if ( packet.Kind == "banner" ) Banner = packet;
			else if ( packet.Kind == "badge" )
			{
				for ( var i = Badges.Count - 1; i >= 0; i-- )
					if ( Badges[i].Subject == packet.Subject ) Badges.RemoveAt( i );
				if ( Badges.Count >= MostBadges ) Badges.RemoveAt( 0 );
				Badges.Add( packet );
			}
			return;
		}

		var options = _options.ContainsKey( id ) ? _options[id] : 0;
		if ( packet.Kind == "meters" ) options = (options & 8) | packet.Value;
		else if ( packet.Kind == "names" ) options = (options & 7) | (packet.Value * 8);
		else if ( packet.Kind == "clear" || packet.Kind == "clearTags" )
		{
			for ( var i = Badges.Count - 1; i >= 0; i-- )
				if ( Badges[i].Module == id ) Badges.RemoveAt( i );
			options &= 7;
			if ( packet.Kind == "clear" )
			{
				if ( Notice is not null && Notice.Module == id ) Notice = null;
				if ( Banner is not null && Banner.Module == id ) Banner = null;
				options = 0;
			}
		}
		if ( options == 0 ) _options.Remove( id );
		else if ( _options.Count < 24 || _options.ContainsKey( id ) ) _options[id] = options;
		Options = 0;
		foreach ( var mask in _options.Values ) Options |= mask;
	}

	public void Expire( double now )
	{
		if ( now < _next ) return;
		_next = double.MaxValue;
		if ( Notice is not null )
		{
			if ( Notice.Until <= now ) Notice = null;
			else _next = Notice.Until;
		}
		if ( Banner is not null )
		{
			if ( Banner.Until <= now ) Banner = null;
			else _next = Math.Min( _next, Banner.Until );
		}
		for ( var i = Badges.Count - 1; i >= 0; i-- )
		{
			if ( Badges[i].Until <= now ) Badges.RemoveAt( i );
			else _next = Math.Min( _next, Badges[i].Until );
		}
	}

	public static int Filled( int value, int maximum ) => value <= 0 || maximum <= 0 ? 0
		: value >= maximum ? 10 : (int)Math.Ceiling( 10.0 * value / maximum );
}
