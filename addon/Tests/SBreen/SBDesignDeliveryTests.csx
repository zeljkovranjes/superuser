public sealed class SBDesignDeliveryTests
{
	List<string> _failures = new List<string>();
	SBDesignDelivery _delivery = new SBDesignDelivery();
	SBDesignBook _book;
	SBDesignPublication _full, _delta;
	List<SBDesignViewer> _viewers = new List<SBDesignViewer>();
	SBDesignViewer _left;
	int _stage, _frame, _leftAt;
	double _now, _slow;
	int _bytes;

	public static SBDesignDeliveryTests Prepare()
	{
		var test = new SBDesignDeliveryTests();
		var schema = new SBDesignSchema();
		schema.Add( "t.*:text:2048=;link.*:design=;mark:text:128=Default" );
		var book = new SBDesignBook( schema );
		test._book = book;
		test.Small();
		for ( int i = 0; i < 12; i++ ) book.Commit( SBDesignTests.Edit( book, "save", "D" + i, SBDesignSizeTests.Sized( schema, 24576, "old" + i, false ) ), text => null );
		var live = SBDesignSizeTests.Sized( schema, 24576, "live", true );
		book.Commit( SBDesignTests.Edit( book, "publish", "Published", live ), text => null );
		test._full = new SBDesignPublication( book, null, text => SBDesignTests.Pieces( text ) );
		var generation = book.Published;
		book.Commit( SBDesignTests.Edit( book, "save", "D0", SBDesignSizeTests.Sized( schema, 24576, "replacement", false ) ), text => null );
		if ( generation == 0 || book.Published != generation ) test._failures.Add( "Private save invalidated the server publication." );
		book.Commit( SBDesignTests.Edit( book, "publish", "Published", live ), text => null );
		if ( book.Published == generation ) test._failures.Add( "Changed linked document did not invalidate the server publication." );
		var splits = 0;
		test._delta = new SBDesignPublication( book, test._full, text => { splits++; return SBDesignTests.Pieces( text ); } );
		var all = test._full.Parts( null );
		var changed = test._delta.Parts( test._full.Ids );
		if ( splits != 1 || changed.Count != 6 || string.Join( "", changed ).Length != 24995 || string.Join( "", changed ).Contains( "old11" ) ) test._failures.Add( "A single change did not send just the manifest and one cell." );
		if ( all.Count != 66 || string.Join( "", all ).Length != 321902 ) test._failures.Add( "Unexpected maximum projection size: " + string.Join( "", all ).Length );
		test.Staging();
		test.SharedBudget();
		test.Start( 1 );
		return test;
	}

	void Staging()
	{
		var drafts = new SBDesignDrafts();
		var viewer = new SBDesignSession( _book.Schema );
		var editor = new SBDesignSession( _book.Schema );
		viewer.Attach( drafts );
		editor.Attach( drafts );
		var parts = _full.Parts( null );
		for ( int i = 0; i < parts.Count; i++ ) viewer.Part( i, parts.Count, parts[i] );
		var rows = SBDesignTests.Pieces( new SBDesignWire( _book, "", null ).Editor( true ) );
		var tag = Guid.NewGuid().ToString( "N" );
		for ( int i = 0; i < rows.Count; i++ ) editor.Part( i, rows.Count, tag + rows[i] );
		// 13 public cells and 12 private rows contend for the single client parse slot.
		for ( int i = 0; i < 24; i++ )
		{
			if ( viewer.Published != -1 || editor.Info( "saved" ) != "" ) _failures.Add( "Partial or multiple documents parsed in frame " + i );
			drafts.Tick();
		}
		if ( viewer.Published != -1 || editor.Info( "saved" ) == "" || !editor.Find( "D0", true ).Get( "mark" ).StartsWith( "replacement" ) ) _failures.Add( "Private list did not become visible atomically on tick 24." );
		drafts.Tick();
		if ( viewer.Published < 0 || !viewer.Find( "D11", false ).Get( "mark" ).StartsWith( "old11" ) || viewer.Info( "saved" ) != "" ) _failures.Add( "Public snapshot did not become visible atomically on tick 25." );
	}

	void SharedBudget()
	{
		var delivery = new SBDesignDelivery();
		var a = new SBDesignViewer( _book.Schema );
		var b = new SBDesignViewer( _book.Schema );
		b.Lane.Player = a.Lane.Player;
		a.Lane.Publish( _full );
		b.Lane.Publish( _full );
		delivery.Schedule( a.Lane );
		delivery.Schedule( b.Lane );
		for ( int i = 0; i < 200; i++ ) delivery.Tick( i / 200.0 );
		if ( a.Frame + b.Frame > SBDesignDelivery.ViewerRate || a.Frame < 50000 || b.Frame < 50000 )
			_failures.Add( "Two scripts bypassed or starved the same connection's real-time budget." );
	}

	void Small()
	{
		var small = new SBDesignPublication( _book, null, text => SBDesignTests.Pieces( text ) );
		var queue = new SBDesignDelivery();
		var a = new SBDesignViewer( _book.Schema );
		var b = new SBDesignViewer( _book.Schema );
		b.Lane.Player = a.Lane.Player;
		a.Lane.Publish( small );
		queue.Schedule( a.Lane );
		if ( a.Complete != 1 || queue.Waiting != 0 ) _failures.Add( "Small publication incurred a frame of latency." );
		var wire = new SBDesignWire( _book, "provider", null );
		var privateParts = new List<string> { Guid.NewGuid().ToString( "N" ) + wire.Editor( true ) };
		b.Editor = true;
		b.Lane.Pending.Add( new SBDesignMessage { Parts = privateParts, Private = true } );
		queue.Schedule( b.Lane );
		b.Session.Advance();
		a.Editor = true;
		a.Lane.Pending.Add( new SBDesignMessage { Parts = new List<string> { privateParts[0], privateParts[0] }, Private = true } );
		queue.Schedule( a.Lane );
		if ( a.Total + b.Total != 2 || queue.Waiting != 1 || b.Session.Info( "chatbox" ) != "provider" ) _failures.Add( "Multiple scripts bypassed one viewer's budget." );
		a.Editor = false;
		queue.Tick( 0.1 );
		if ( a.Session.Info( "chatbox" ) != "" || queue.Waiting > 0 || a.Total != 1 ) _failures.Add( "Queued editor snapshot survived loss of permission." );
	}

	void Start( int count )
	{
		_frame = 0;
		_viewers.Clear();
		for ( int i = 0; i < count; i++ )
		{
			var viewer = new SBDesignViewer( _book.Schema );
			_viewers.Add( viewer );
			viewer.Lane.Publish( _full );
			if ( viewer.Lane.Pending[0].Parts != _full.Parts( null ) ) _failures.Add( "Full payload not shared between viewers." );
			_delivery.Schedule( viewer.Lane );
		}
	}

	void Replace()
	{
		_left = _viewers[0];
		_leftAt = _left.Total;
		_delivery.Forget( _left.Lane );
		var rejoin = new SBDesignViewer( _book.Schema );
		rejoin.Lane.Player = _left.Lane.Player;
		_viewers[0] = rejoin;
		foreach ( var viewer in _viewers )
		{
			if ( viewer.Session.Active.Get( "mark" ) != "Default" ) _failures.Add( "Incomplete superseded version became visible." );
			viewer.Lane.Publish( _delta );
			_delivery.Schedule( viewer.Lane );
		}
	}

	public static bool Step( SBDesignDeliveryTests test ) => test.Frame();

	bool Frame()
	{
		var fps = _stage == 5 ? 200 : 20;
		if ( _stage == 4 && _frame == 215 ) Replace();
		_frame++;
		_now += 1.0 / fps;
		_delivery.Tick( _now );
		var parsing = false;
		foreach ( var viewer in _viewers )
		{
			_bytes += viewer.Frame;
			viewer.Bytes += viewer.Frame;
			if ( viewer.Bytes > SBDesignDelivery.ViewerRate ) _failures.Add( "Viewer bandwidth exceeded." );
			if ( _frame % fps == 0 ) viewer.Bytes = 0;
			viewer.Frame = 0;
			if ( viewer.Session.Pending ) { viewer.Session.Advance(); parsing = parsing || viewer.Session.Pending; }
		}
		if ( _bytes > SBDesignDelivery.ServerRate ) _failures.Add( "Server bandwidth exceeded." );
		if ( _frame % fps == 0 ) _bytes = 0;
		if ( _delivery.Waiting != 0 || parsing ) return false;
		_bytes = 0;
		foreach ( var viewer in _viewers ) viewer.Bytes = 0;
		var seconds = (double)_frame / fps;
		if ( _stage == 2 ) _slow = seconds;
		if ( _stage == 5 && (Math.Abs( seconds - _slow ) > 0.8 || seconds < 19.6 || seconds > 23) ) _failures.Add( "64-viewer transfer varied by frame rate: 20 FPS " + _slow + "s vs 200 FPS " + seconds + "s." );
		foreach ( var viewer in _viewers )
		{
			if ( viewer.Problem != "" ) _failures.Add( viewer.Problem );
			if ( viewer.Complete != (_stage == 3 ? 2 : 1) || !viewer.Session.Active.Get( "mark" ).StartsWith( "live" )
				|| !viewer.Session.Find( "D0", false ).Get( "mark" ).StartsWith( _stage == 3 || _stage == 4 ? "replacement" : "old0" )
				|| !viewer.Session.Find( "D11", false ).Get( "mark" ).StartsWith( "old11" ) ) _failures.Add( "Incorrect or torn publication at stage " + _stage );
		}
		if ( _stage == 4 )
		{
			if ( _left.Total != _leftAt || _left.Complete != 0 || _left.Lane.Pending.Count != 0 ) _failures.Add( "Departed lease kept receiving a publication." );
		}
		if ( _stage == 5 ) return true;
		_stage++;
		if ( _stage == 3 )
		{
			_frame = 0;
			foreach ( var viewer in _viewers ) { viewer.Lane.Publish( _delta ); _delivery.Schedule( viewer.Lane ); }
		}
		else Start( _stage == 1 ? 16 : 64 );
		return false;
	}

	public static List<string> Run( SBDesignDeliveryTests test ) => test._failures;
}
