/// <summary>
/// Loose bodies around players, reported only when there is something new to say: moved, appeared, gone, or not
/// mentioned for a while. A still build costs almost nothing, and a moving prop is never skipped for a still one.
/// </summary>
public sealed class SBLooseWatch
{
	const int MaximumBodies = 4096;
	const int MaximumKnown = 192;
	const double Refresh = 5;
	SBWorldSignalSandbox _view;
	Dictionary<GameObject, SBLooseBody> _known = new Dictionary<GameObject, SBLooseBody>();
	List<SBLooseBody> _due = new List<SBLooseBody>();
	List<Vector3> _players = new List<Vector3>();
	int _round;
	public List<string> Keys { get; private set; } = new List<string>();

	public SBLooseWatch( SBWorldSignalSandbox view ) { _view = view; }

	public SBLooseBody Find( GameObject go ) => go is not null && _known.ContainsKey( go ) ? _known[go] : null;

	bool Near( Vector3 point, float squared )
	{
		foreach ( var player in _players ) if ( (player - point).LengthSquared <= squared ) return true;
		return false;
	}

	void Players()
	{
		_players.Clear();
		foreach ( var body in _view.Host.Scene.GetAllComponents<PlayerController>() )
			if ( body.Active && _view.Objects.Visible( body.GameObject ) ) _players.Add( body.WorldPosition );
	}

	public int Collect( double radius, int limit )
	{
		Keys.Clear();
		_due.Clear();
		if ( radius <= 0 || radius > 4096 || limit < 1 || limit > 128 || !_view.Scan() ) return 0;
		var now = RealTime.NowDouble;
		var squared = (float)(radius * radius);
		Players();
		_round++;
		var seen = 0;
		foreach ( var body in _view.Host.Scene.GetAllComponents<Rigidbody>() )
		{
			if ( ++seen > MaximumBodies ) break;
			var go = body.GameObject;
			var pose = body.WorldTransform;
			var known = Find( go );
			if ( !pose.IsValid || !Near( pose.Position, squared ) || known is null && _known.Count >= MaximumKnown ) continue;
			// Held weapons and the player's own capsule belong to the player's pose.
			if ( known is null && (go.Components.GetInAncestorsOrSelf<PlayerController>() is not null || !_view.Objects.Visible( go )) ) continue;
			if ( known is null )
			{
				known = new SBLooseBody { Item = go, Since = now };
				_known.Add( go, known );
				known.Rank = 2;
			}
			else if ( !_view.Objects.Visible( go ) ) continue;
			else if ( known.Moved( pose ) ) { known.Since = now; known.Rank = 1; }
			else known.Rank = now - known.Sent >= Refresh ? 3 : 0;
			// Nothing was told about it yet: it still is new, however often it was seen.
			if ( known.Sent == 0 ) known.Rank = 2;
			known.Round = _round;
			known.Next = pose;
			if ( known.Rank > 0 ) _due.Add( known );
		}
		foreach ( var item in _known.Values )
		{
			if ( item.Round == _round ) continue;
			item.Rank = 0;
			_due.Add( item );
		}
		_due.Sort( ( a, b ) => a.Rank != b.Rank ? a.Rank - b.Rank : a.Sent.CompareTo( b.Sent ) );
		foreach ( var item in _due )
		{
			if ( Keys.Count >= limit ) break;
			if ( item.Rank == 0 )
			{
				if ( item.Key != "" ) Keys.Add( item.Key );
				_known.Remove( item.Item );
				continue;
			}
			var key = _view.Objects.Observe( item.Item );
			if ( key == "" ) continue;
			item.Key = key;
			item.Pose = item.Next;
			item.Sent = now;
			Keys.Add( key );
		}
		return Keys.Count;
	}
}
