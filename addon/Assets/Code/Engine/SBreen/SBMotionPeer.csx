/// <summary>One bounded caller's outstanding poll tags and reply queue. Tags never act as credentials.</summary>
public sealed class SBMotionPeer
{
	public Connection Player { get; private set; }
	public double Next { get; private set; }
	public string Position { get; private set; } = "";
	public double At { get; private set; } = -1;
	public int Waiting { get; private set; }
	Guid[] _tickets = new Guid[16];
	double[] _sent = new double[16];
	int _next;
	int _answers;
	double _window;
	Guid[] _tags = new Guid[4];
	string[] _points = new string[4];
	double[] _times = new double[4];
	bool[] _matched = new bool[4];
	bool[] _intact = new bool[4];
	int _head;

	public SBMotionPeer( Connection player ) { Player = player; }

	public Guid Begin( double now )
	{
		Next = now + 0.25;
		var tag = Guid.NewGuid();
		_tickets[_next] = tag;
		_sent[_next] = now;
		_next = (_next + 1) % _tickets.Length;
		return tag;
	}

	public bool Admit( double now )
	{
		if ( now > Next + 60 ) return false;
		if ( now >= _window ) { _window = now + 1.0; _answers = 0; }
		if ( _answers >= 8 ) return false;
		_answers++;
		return true;
	}

	public bool Match( Guid tag, bool intact, string point, double now )
	{
		if ( tag == Guid.Empty ) return false;
		for ( int i = 0; i < _tickets.Length; i++ )
		{
			if ( _tickets[i] != tag || now - _sent[i] > 60 ) continue;
			if ( intact )
			{
				_tickets[i] = Guid.Empty;
				Position = point;
				At = now;
			}
			return true;
		}
		return false;
	}

	public void Enqueue( Guid tag, string point, double now, bool matched, bool intact )
	{
		var index = (_head + Waiting) % _tags.Length;
		_tags[index] = tag;
		_points[index] = point;
		_times[index] = now;
		_matched[index] = matched;
		_intact[index] = intact;
		Waiting++;
	}

	public List<SBValue> Dequeue( string id )
	{
		var index = _head;
		_head = (_head + 1) % _tags.Length;
		Waiting--;
		if ( id is null ) return null;
		return new List<SBValue> { new SBValue( "player", id ), SBDataValue.Text( _tags[index].ToString( "N" ) ),
			SBDataValue.Bool( _matched[index] ), SBDataValue.Bool( _intact[index] ), SBDataValue.Text( _points[index] ), SBDataValue.Number( _times[index] ) };
	}
}
