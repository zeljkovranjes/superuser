/// <summary>Withdrawals that land anywhere in an update. Every viewer is compared with what that viewer may see.</summary>
public sealed class SBPublicWithdrawalTests
{
	const int Players = 9;
	const string Open = "track:score", Shut = "track:note", Gate = "track.see";
	readonly SBPublicFrame _frame = new SBPublicFrame();
	readonly SBPublicKeys _keys = new SBPublicKeys();
	readonly List<SBPublicChannel> _groups = new List<SBPublicChannel>();
	readonly List<SBPublicRecipient> _viewers = new List<SBPublicRecipient>();
	readonly List<SBPublicCache> _caches = new List<SBPublicCache>();
	readonly List<Guid> _leases = new List<Guid>();
	readonly SBPublicRow[] _rows = new SBPublicRow[Players];
	// What the module has published right now, by player. An empty text is a cleared value.
	readonly string[] _open = new string[Players];
	readonly string[] _shut = new string[Players];
	readonly bool[] _gated = new bool[Players];
	readonly bool[] _vanished = new bool[Players];
	// Texts that were taken back. No packet may carry one to a viewer without the right to see it.
	readonly HashSet<string> _gone = new HashSet<string>();
	readonly HashSet<string> _private = new HashSet<string>();
	string _error = "";
	int _stamp, _seed;

	SBPublicWithdrawalTests( int seed )
	{
		_seed = seed;
		_keys.Add( Open );
		_keys.Add( Shut );
		_keys.Add( "health" );
		for ( int i = 0; i < 3; i++ )
		{
			var access = new SBPublicAccess { Keys = _keys };
			if ( i != 0 ) access.Gates.Add( Gate );
			// A third audience that sees the same as the second. Moving there is a new snapshot.
			if ( i == 2 ) access.Hidden.Add( Guid.NewGuid().ToString() );
			_groups.Add( new SBPublicChannel( access ) );
		}
		for ( int i = 0; i < Players; i++ )
		{
			_rows[i] = new SBPublicRow { Ticket = Guid.NewGuid().ToString(), Slot = i };
			_frame.Subject( _rows[i].Ticket, false );
			_open[i] = Fresh();
			_shut[i] = Fresh();
			_gated[i] = true;
			_private.Add( _shut[i] );
		}
	}

	int Next( int below )
	{
		_seed = (int)((_seed * 48271L) % 2147483647L);
		return _seed % below;
	}

	string Fresh() => "<" + ++_stamp + ">";

	void View( int group )
	{
		var lease = Guid.NewGuid();
		var cache = new SBPublicCache( lease );
		var viewer = new SBPublicRecipient();
		viewer.Send = packet =>
		{
			if ( !cache.Receive( lease, packet ) ) _error = "rejected a packet";
			foreach ( var text in _gone ) if ( packet.Contains( text ) ) _error = "sent a withdrawn text";
			if ( viewer.Channel == _groups[0] ) foreach ( var text in _private ) if ( packet.Contains( text ) ) _error = "sent a private text";
		};
		_viewers.Add( viewer );
		_caches.Add( cache );
		_leases.Add( lease );
		viewer.Join( _groups[group], lease );
	}

	void Cut( int player, string key )
	{
		var ticket = _rows[player].Ticket;
		var slot = _frame.Withdraw( ticket, key );
		foreach ( var group in _groups ) group.Withdraw( ticket, slot, key );
		if ( key != "" && _rows[player].SentRevision != -1 ) _rows[player].SentRevision = -2;
	}

	void Vanish( int player )
	{
		if ( _vanished[player] ) return;
		_vanished[player] = true;
		_frame.Tickets.Remove( _rows[player].Ticket );
		Cut( player, "" );
		if ( _open[player] != "" ) _gone.Add( _open[player] );
		_gone.Add( _shut[player] );
	}

	void Return( int player )
	{
		if ( !_vanished[player] ) return;
		_vanished[player] = false;
		_frame.Subject( _rows[player].Ticket, false );
		_rows[player].SentRevision = -1;
		_gone.Remove( _open[player] );
		_gone.Remove( _shut[player] );
	}

	void Clear( int player )
	{
		if ( _open[player] == "" ) { _open[player] = Fresh(); return; }
		if ( !_vanished[player] ) Cut( player, Open );
		_gone.Add( _open[player] );
		_open[player] = "";
	}

	// The same value, now behind a permission or in front of it.
	void Restrict( int player )
	{
		if ( !_vanished[player] ) Cut( player, Shut );
		_gated[player] = !_gated[player];
		if ( _gated[player] ) _private.Add( _shut[player] );
		else _private.Remove( _shut[player] );
	}

	void Sample()
	{
		_frame.Begin( _keys.Hot );
		for ( int i = 0; i < Players; i++ )
		{
			if ( _vanished[i] ) continue;
			var row = _rows[i];
			row.Begin();
			row.Number( SBPublicRow.Health, i + 10 );
			if ( _open[i] != "" ) row.Set( Open, _open[i] );
			row.Set( Shut, _shut[i], _gated[i] ? Gate : "" );
			row.End();
			_frame.Add( row );
		}
		_frame.Finish();
	}

	bool Finished()
	{
		foreach ( var group in _groups ) if ( group.Finished != _frame.Round ) return false;
		return true;
	}

	// A time limit that is always up: one unit of work for one group.
	void Step()
	{
		if ( Finished() ) { Sample(); return; }
		var group = _groups[Next( _groups.Count )];
		if ( group.Finished != _frame.Round && group.Step( _frame, 0 ) ) group.Finished = _frame.Round;
	}

	void Settle()
	{
		for ( int i = 0; i < 4000 && !Finished(); i++ ) Step();
		if ( !Finished() ) _error = "an update did not finish";
	}

	string Shown( int viewer, int player, string key ) => _caches[viewer].Value( _rows[player].Ticket, key, true );

	void Compare()
	{
		for ( int v = 0; v < _viewers.Count && _error == ""; v++ )
		{
			var trusted = _viewers[v].Channel != _groups[0];
			for ( int i = 0; i < Players; i++ )
			{
				var here = !_vanished[i];
				if ( Shown( v, i, "health" ) != (here ? (i + 10).ToString() : "") ) _error = "wrong number";
				if ( Shown( v, i, Open ) != (here ? _open[i] : "") ) _error = "wrong open text";
				if ( Shown( v, i, Shut ) != (here && (trusted || !_gated[i]) ? _shut[i] : "") ) _error = "wrong private text";
			}
		}
	}

	string Shuffle()
	{
		for ( int i = 0; i < 4; i++ ) View( i % 3 );
		for ( int i = 0; i < 400 && _error == ""; i++ )
		{
			var player = Next( Players );
			switch ( Next( 24 ) )
			{
				case 0: Vanish( player ); break;
				case 1: Return( player ); break;
				case 2: Clear( player ); break;
				case 3: Restrict( player ); break;
				case 4: Vanish( player ); Step(); Return( player ); break;
				case 5: if ( _viewers.Count < 8 ) View( Next( 3 ) ); break;
				case 6:
					var viewer = Next( _viewers.Count );
					_viewers[viewer].Join( _groups[Next( 3 )], _leases[viewer] );
					break;
				default: Step(); break;
			}
			for ( int v = 0; v < _viewers.Count; v++ ) if ( _vanished[player] && Shown( v, player, "health" ) + Shown( v, player, Open ) != "" ) _error = "kept a vanished player";
		}
		Settle();
		Sample();
		Settle();
		Compare();
		return _error;
	}

	// Rows are written, the time is up, and only then something is taken back.
	static void BeforeSending( List<string> errors, string what )
	{
		var test = new SBPublicWithdrawalTests( 1 );
		test.View( 0 );
		test.View( 1 );
		test.Sample();
		test.Settle();
		for ( int i = 0; i < Players; i++ )
		{
			test._open[i] = test.Fresh();
			test._shut[i] = test.Fresh();
			test._gated[i] = false;
		}
		test._private.Clear();
		test.Sample();
		foreach ( var group in test._groups ) for ( int i = 0; i < 5; i++ ) group.Step( test._frame, 0 );
		if ( what == "vanish" ) test.Vanish( 1 );
		else if ( what == "clear" ) test.Clear( 1 );
		else test.Restrict( 1 );
		test.Settle();
		test.Sample();
		test.Settle();
		test.Compare();
		if ( test._error != "" ) errors.Add( "Between writing and sending, " + what + ": " + test._error + "." );
	}

	public static List<string> Run()
	{
		var errors = new List<string>();
		BeforeSending( errors, "vanish" );
		BeforeSending( errors, "clear" );
		BeforeSending( errors, "permission" );
		for ( int seed = 1; seed <= 60 && errors.Count == 0; seed++ )
		{
			var error = new SBPublicWithdrawalTests( seed * 7919 ).Shuffle();
			if ( error != "" ) errors.Add( "Random run " + seed + ": " + error + "." );
		}
		return errors;
	}
}
