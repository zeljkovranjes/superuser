/// <summary>Values that come back after being cleared, access that changes under way and marks that belong to one viewer.</summary>
public sealed class SBPublicRegressionTests : SBHost
{
	readonly Guid _lease = Guid.NewGuid();
	readonly SBPublicRecipient _target = new SBPublicRecipient();
	readonly SBPublicFrame _frame = new SBPublicFrame();
	readonly SBPublicRow _row = new SBPublicRow { Ticket = Guid.NewGuid().ToString(), Slot = 0 };
	readonly SBPublicKeys _keys = new SBPublicKeys();
	readonly List<SBPublicChannel> _groups = new List<SBPublicChannel>();
	readonly List<string> _wire = new List<string>();
	SBPublicCache _cache;
	const string Key = "track:score";
	const string Gate = "track.see";

	public override SBPublicCell Cell( string steamId, string key ) => _cache.Bind( _row.Ticket, key );
	void Receive( string packet )
	{
		if ( !_cache.Receive( _lease, packet ) ) throw new Exception( "Rejected a public packet." );
		_wire.Add( packet );
	}

	string Text => _cache.Value( _row.Ticket, Key, true );

	SBPublicChannel Group( bool granted, SBPublicKeys keys = null )
	{
		var access = new SBPublicAccess { Keys = keys ?? _keys };
		if ( granted ) access.Gates.Add( Gate );
		var channel = new SBPublicChannel( access );
		_groups.Add( channel );
		return channel;
	}

	void Flush()
	{
		for ( int i = 0; i < 64; i++ ) if ( _frame.Dispatch( _groups, long.MaxValue ) ) return;
		throw new Exception( "A grouped update did not finish." );
	}

	void Begin( string text )
	{
		_frame.Begin( _keys.Hot );
		_row.Begin();
		if ( text != "" ) _row.Set( Key, text, Gate );
		_row.End();
		_frame.Add( _row );
		_frame.Finish();
	}

	void Sample( string text )
	{
		Begin( text );
		Flush();
	}

	void Open()
	{
		_cache = new SBPublicCache( _lease );
		_target.Send = Receive;
		_keys.Add( Key );
		_frame.Subject( _row.Ticket, false );
		_target.Join( Group( true ), _lease );
		Sample( "one" );
	}

	SBGuiRun Screen()
	{
		var program = SBCompiler.Compile( "module \"track\" {} gui.surface(\"car\",layer:\"hud\") on(\"gui.open\")(s){gui.template(\"car\")} "
			+ "on(\"gui.render\")(s){gui.text(\"{value}\",\"\",\"score\") gui.bind(\"track:score\",missing:\"-\")}" );
		return new SBGuiRun( program, program.Gui.Surfaces["car"], new SBGuiState(), this ) { Templates = new SBGuiTemplates( program, null ) };
	}

	string Shown( SBGuiRun run )
	{
		run.State.Revision++;
		for ( int i = 0; i < 64 && run.Pending; i++ ) run.Render( run.Renders + i );
		return run.Tree.Nodes["score"].Text;
	}

	void Mounted( List<string> errors )
	{
		Open();
		var run = Screen();
		if ( Shown( run ) != "one" ) errors.Add( "No initial sample in mounted screen." );
		Sample( "" );
		if ( Shown( run ) != "-" ) errors.Add( "Withdrawn score still visible." );
		Sample( "three" );
		if ( Shown( run ) != "three" ) errors.Add( "Present-at-bind input never recovered after a clear and republish." );
	}

	// The viewer vanishes and returns. The app revokes every surface whose subject is pending, their own screen included.
	void Own( List<string> errors )
	{
		Open();
		var run = Screen();
		Shown( run );
		_cache.Hide( _row.Ticket, true );
		if ( !_cache.Pending.Contains( _row.Ticket ) ) errors.Add( "Vanishing did not mark the viewer's own values." );
		run.Revoke();
		if ( Shown( run ) != "-" ) errors.Add( "A vanished player's own screen kept its value." );
		_cache.Pending.Clear();
		_cache.Hide( _row.Ticket, false );
		if ( !_cache.Pending.Contains( _row.Ticket ) ) errors.Add( "Returning did not mark the viewer's own values." );
		run.Revoke();
		Sample( "four" );
		if ( Shown( run ) != "four" ) errors.Add( "The viewer's own screen stayed blank after vanish and unvanish." );
	}

	void DoubleMove( List<string> errors )
	{
		Open();
		var held = Cell( "", Key );
		var interim = Group( true );
		interim.Access.Hidden.Add( Guid.NewGuid().ToString() );
		_target.Join( interim, _lease );
		_target.Join( Group( false ), _lease );
		if ( held.Available || Text != "" ) errors.Add( "Retained privileged data after losing access during a regroup." );
		Sample( "new secret" );
		if ( Text != "" ) errors.Add( "Received privileged data after losing access during a regroup." );
	}

	// A viewer between two groups still holds the old group's value when the module clears it.
	void ClearedBetweenGroups( List<string> errors )
	{
		Open();
		var next = Group( true );
		next.Access.Hidden.Add( Guid.NewGuid().ToString() );
		_target.Join( next, _lease );
		var slot = _frame.Withdraw( _row.Ticket, Key );
		foreach ( var group in _groups ) group.Withdraw( _row.Ticket, slot, Key );
		if ( Text != "" ) errors.Add( "A cleared value waited for the next group's snapshot." );
	}

	// The second member still waits for a packet that holds the value when it is taken back.
	void HalfDelivered( List<string> errors )
	{
		Open();
		var late = new SBPublicRegressionTests();
		late._cache = new SBPublicCache( late._lease );
		late._target.Send = late.Receive;
		late._target.Join( _groups[0], late._lease );
		Sample( "two" );
		Begin( "top secret" );
		for ( int i = 0; i < 8 && Text == "two"; i++ ) _groups[0].Step( _frame, 0 );
		if ( Text != "top secret" || late._cache.Value( _row.Ticket, Key, true ) != "two" ) errors.Add( "The delivery was not interrupted between two members." );
		_groups[0].Withdraw( _row.Ticket, _frame.Withdraw( _row.Ticket, Key ), Key );
		Flush();
		foreach ( var packet in late._wire ) if ( packet.Contains( "top secret" ) ) errors.Add( "A withdrawn value left in a packet that was already encoded." );
		if ( Text != "" || late._cache.Value( _row.Ticket, Key, true ) != "" ) errors.Add( "A withdrawn value stayed with part of the group." );
		Sample( "open" );
		if ( Text != "open" || late._cache.Value( _row.Ticket, Key, true ) != "open" ) errors.Add( "A value cleared during delivery never came back." );
	}

	// One module sets and clears a status on player 7 while the first snapshot of 64 players is on its way.
	static void Busy( List<string> errors )
	{
		var data = new SBPublicFixture( 64 );
		var frame = new SBPublicFrame();
		var keys = new SBPublicKeys();
		foreach ( var key in new string[] { "rank", "team", "roles", "health", Key } ) keys.Add( key );
		var group = new SBPublicChannel( new SBPublicAccess { Keys = keys } );
		var groups = new List<SBPublicChannel> { group };
		var cache = new SBPublicCache( Guid.Empty );
		var lease = Guid.NewGuid();
		cache = new SBPublicCache( lease );
		var viewer = new SBPublicRecipient { Send = packet => cache.Receive( lease, packet ) };
		viewer.Join( group, lease );
		for ( int i = 0; i < 64; i++ )
		{
			data.Rows[i].Slot = i;
			data.Rows[i].Ticket = data.Tickets[i];
			frame.Subject( data.Tickets[i], false );
		}
		for ( int round = 1; round <= 3; round++ )
		{
			frame.Begin( keys.Hot );
			for ( int i = 0; i < 64; i++ )
			{
				var row = data.Rows[i];
				row.Begin();
				row.Number( SBPublicRow.Health, round );
				row.Values["rank"] = "Builder";
				row.Values["roles"] = "builder,player";
				if ( i == 7 ) row.Values[Key] = "stunned";
				row.End();
				frame.Add( row );
			}
			frame.Finish();
			var steps = 0;
			while ( !frame.Dispatch( groups, long.MaxValue ) )
			{
				if ( ++steps > 40 ) { errors.Add( "Clearing a value restarted the update for everyone." ); return; }
				group.Withdraw( data.Tickets[7], frame.Withdraw( data.Tickets[7], Key ), Key );
				frame.Regroup( groups );
			}
			if ( cache.Value( data.Tickets[63], "health", true ) != round.ToString() || cache.Value( data.Tickets[7], "health", true ) != round.ToString()
				|| cache.Value( data.Tickets[7], Key, true ) != "" || cache.Value( data.Tickets[7], "rank", true ) != "Builder" ) errors.Add( "A busy module froze or damaged other values in round " + round + "." );
		}
	}

	// Friends lists differ, the shared packets do not. A label changes its mark and its shared value in one step.
	void PrivateMarks( List<string> errors )
	{
		var other = new SBPublicRegressionTests();
		var buddies = new SuperuserPropProtectionBuddies();
		var viewer = "76561198000000001";
		var stranger = "76561198000000002";
		var subject = "76561198000000003";
		buddies.Add( viewer, subject );
		var visible = new Dictionary<string, SBPublicRow> { [subject] = _row };
		_keys.Add( "health" );
		_keys.Add( "buddy" );
		_frame.Subject( _row.Ticket, false );
		var group = Group( false );
		var seen = new List<string>();
		_cache = new SBPublicCache( _lease );
		_target.Send = packet =>
		{
			Receive( packet );
			var state = _cache.Value( _row.Ticket, "health", true ) + _cache.Value( _row.Ticket, "buddy", true );
			if ( state != "" && !seen.Contains( state ) ) seen.Add( state );
		};
		other._cache = new SBPublicCache( other._lease );
		other._target.Send = other.Receive;
		_target.Marks = SBPublicMarks.Encode( buddies, viewer, visible, group.Access.Hidden );
		other._target.Marks = SBPublicMarks.Encode( buddies, stranger, visible, group.Access.Hidden );
		_target.Join( group, _lease );
		other._target.Join( group, other._lease );
		Vital( 5 );
		if ( string.Join( ",", seen ) != "5true" ) errors.Add( "A new label appeared without its mark: " + string.Join( ",", seen ) );
		buddies = new SuperuserPropProtectionBuddies();
		_target.Marks = SBPublicMarks.Encode( buddies, viewer, visible, group.Access.Hidden );
		Vital( 6 );
		if ( string.Join( ",", seen ) != "5true,6false" ) errors.Add( "A label mixed the old mark with the new value: " + string.Join( ",", seen ) );
		buddies.Add( viewer, subject );
		_target.Marks = SBPublicMarks.Encode( buddies, viewer, visible, group.Access.Hidden );
		Vital( 6 );
		if ( string.Join( ",", seen ) != "5true,6false,6true" ) errors.Add( "A mark without a shared change was lost." );
		var mine = Shared( _wire );
		var theirs = Shared( other._wire );
		if ( mine != theirs || mine.Contains( "buddy" ) ) errors.Add( "One viewer's buddies changed the shared packets." );
		if ( other._cache.Value( _row.Ticket, "buddy", true ) != "false" || other._wire.Count != 4 ) errors.Add( "Another viewer could notice a changed buddy list." );
		_target.Marks = SBPublicMarks.None;
		Vital( 6 );
		if ( _cache.Value( _row.Ticket, "buddy", true ) != "" || _cache.Value( _row.Ticket, "health", true ) != "6" ) errors.Add( "Marks survived the end of the buddy list." );
	}

	void Vital( int health )
	{
		_frame.Begin( _keys.Hot );
		_row.Begin();
		_row.Number( SBPublicRow.Health, health );
		_row.End();
		_frame.Add( _row );
		_frame.Finish();
		Flush();
	}

	static string Shared( List<string> wire )
	{
		var text = new StringBuilder();
		foreach ( var packet in wire ) if ( packet[0] != SBPublicMarks.Tag ) text.Append( packet ).Append( '\n' );
		return text.ToString();
	}

	static void Slices( List<string> errors )
	{
		if ( SBPublicFrame.Budget( 1.0 / 200 ) != 4000 || SBPublicFrame.Budget( 1.0 / 60 ) != 4000 || SBPublicFrame.Budget( 0.05 ) != 8500 || SBPublicFrame.Budget( 3 ) != 8500
			|| SBPublicFrame.Burst( 1.0 / 60 ) != 1 || SBPublicFrame.Burst( 0.05 ) != 3 ) errors.Add( "The time limit does not follow the frame time, or can pass a millisecond." );
	}

	public static List<string> Run()
	{
		var errors = new List<string>();
		new SBPublicRegressionTests().Mounted( errors );
		new SBPublicRegressionTests().Own( errors );
		new SBPublicRegressionTests().DoubleMove( errors );
		new SBPublicRegressionTests().ClearedBetweenGroups( errors );
		new SBPublicRegressionTests().HalfDelivered( errors );
		new SBPublicRegressionTests().PrivateMarks( errors );
		Busy( errors );
		Slices( errors );
		return errors;
	}
}
