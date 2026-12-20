/// <summary>
/// A local sketch is not a host draft. On explicit Save or Edit in world, acquire the real builder,
/// check the source hasn't changed, and replace only the suffix after the last common corner. The
/// builder alone accepts points. Never retry a missing acknowledgement: undo isn't idempotent.
/// </summary>
public sealed class SuperuserAreaTransfer
{
	const float AnswerSeconds = 8f;
	// Start the gap at receipt, not dispatch: even a burst arriving at the server stays clear of 60 ms.
	const float ActionGap = 0.08f;
	const float Reach = 16384f + 256f;
	SuperuserLayer _layer;
	SuperuserMenuData _data;
	SuperuserAreaVolume _source;
	SuperuserAreaVolume _target;
	SuperuserAreaVolume _view;
	bool _world;
	int _prefix;
	bool _adding;
	int _request;
	int _expected;
	float _deadline;
	float _next;
	string _phase = "open";
	bool _closed;
	bool _received;
	bool _stopped;

	public string Status { get; private set; }
	public string Error { get; private set; }
	public bool Finished { get; private set; }
	public bool Saving => _phase == "save";
	public SuperuserAreaVolume Handoff { get; private set; }

	public void Cancel()
	{
		if ( !Saving ) _stopped = true;
	}

	public SuperuserAreaTransfer( SuperuserLayer layer, SuperuserAreaVolume source, SuperuserAreaVolume target, bool world )
	{
		_layer = layer;
		_data = SuperuserMenuSections.Data( layer );
		_source = source;
		_target = target;
		_world = world;
		var count = Math.Min( source.Count, target.Count );
		for ( int i = 0; i < count && Point( source, i ) == Point( target, i ); i++ ) _prefix++;
	}

	public static Vector3 Point( SuperuserAreaVolume shape, int index )
	{
		return new Vector3( shape.PointX( index ), shape.PointY( index ), shape.Ground( index ) );
	}

	static bool Matches( SuperuserAreaVolume view, SuperuserAreaVolume expected, int count )
	{
		if ( view.Count != count ) return false;
		for ( int i = 0; i < count; i++ ) if ( Point( view, i ) != Point( expected, i ) ) return false;
		return true;
	}

	public string Begin()
	{
		if ( _prefix < _target.Count )
		{
			var body = SuperuserAreasEditor.LocalBody( Game.ActiveScene );
			if ( body is null || !body.IsValid() ) return SuperuserLocale.Text( "Spawn before placing points." );
			var here = body.WorldPosition;
			for ( int i = _prefix; i < _target.Count; i++ )
			{
				var point = Point( _target, i );
				if ( here.Distance( point ) > Reach ) return SuperuserLocale.Format( "Move within 16,640 units of point {0} before sending this outline.", (i + 1).ToString(), null, null );
			}
		}
		Status = SuperuserLocale.Text( "Opening the server draft..." );
		Deadline();
		_request = _data.Run( "area edit " + SuperuserMenuLines.Quote( _target.Name ) );
		return _request == 0 ? SuperuserLocale.Text( "Couldn't send request." ) : null;
	}

	void Deadline()
	{
		_deadline = RealTime.Now + AnswerSeconds;
		_received = false;
	}

	// AreaView may precede the menu answer, including synchronously on a listen server.
	public bool Receive( SuperuserAreaVolume draft )
	{
		if ( draft is not null && draft.Name != _target.Name )
		{
			Error = SuperuserLocale.Text( "Another area is being edited. Save or cancel it first." );
			Finished = true;
			return false;
		}
		_view = draft;
		_closed = draft is null;
		_received = true;
		return true;
	}

	void Stop( SuperuserAreasNet net, string reason )
	{
		Error = reason;
		if ( _closed || _phase == "cancel" ) { Finished = true; return; }
		_phase = "cancel";
		Status = SuperuserLocale.Text( "Closing the server draft..." );
		Deadline();
		net.AreaAction( "cancel", Vector3.Zero );
	}

	// Driven by the editor (not the popup): even if Escape closed the menu before /area edit
	// arrived, we still receive the draft and release it. No further edits once the layer closes.
	public void Step( SuperuserAreasNet net )
	{
		if ( Finished ) return;
		var expired = RealTime.Now >= _deadline;
		if ( _phase == "cancel" )
		{
			if ( expired && !_closed ) Error = SuperuserLocale.Text( "No cancellation reply. Check the draft with /area cancel." );
			Finished = _closed || expired;
			return;
		}
		var gone = !_layer.IsValid || _layer.IsClosing || !_data.Has( SuperuserAreasModule.Manage );
		if ( _closed && !Saving ) { Stop( net, SuperuserLocale.Text( "The server closed this draft." ) ); return; }
		// An options command is also /area edit. Never send cancel ahead of it: arriving
		// after cancel would open a fresh, orphaned draft on the host.
		if ( (gone || _stopped) && !Saving && _view is not null && (_request == 0 || _received) )
		{
			Stop( net, SuperuserLocale.Text( "Stopped. Your local outline has not been saved." ) );
			return;
		}
		if ( _request != 0 )
		{
			var result = _data.Result( _request );
			if ( result is not null && result.State == "failed" )
			{
				var reason = result.Text != "" ? result.Text : SuperuserLocale.Text( "The server refused it." );
				if ( _phase == "open" && _view is null ) { Error = reason; Finished = true; }
				else Stop( net, reason );
				return;
			}
			if ( result is not null && result.State == "ok" ) _request = 0;
		}
		if ( _request != 0 || !_received || (Saving && !_closed) )
		{
			if ( expired ) Stop( net, Saving ? SuperuserLocale.Text( "Save not confirmed. Check the area list before retrying." ) : SuperuserLocale.Text( "No reply from the builder. Check your reach and connection." ) );
			return;
		}
		if ( Saving ) { Finished = true; return; }
		if ( _phase == "open" )
		{
			if ( !Matches( _view, _source, _source.Count ) || _view.Height != _source.Height || _view.Depth != _source.Depth )
			{
				Stop( net, SuperuserLocale.Text( "The saved shape changed or this name is taken. Reopen the area or choose another name." ) );
				return;
			}
			if ( _view.Height != _target.Height || _view.Depth != _target.Depth )
			{
				_phase = "bounds";
				Status = SuperuserLocale.Text( "Setting height and depth..." );
				Deadline();
				_request = _data.Run( "area edit " + SuperuserMenuLines.Quote( _target.Name ) + " " + _target.Height + " " + _target.Depth );
				return;
			}
			_expected = _source.Count;
		}
		if ( _phase == "bounds" ) _expected = _source.Count;
		if ( _phase == "ready" && RealTime.Now < _next ) return;
		if ( !Matches( _view, _adding ? _target : _source, _expected ) || _view.Height != _target.Height || _view.Depth != _target.Depth )
		{
			Stop( net, SuperuserLocale.Text( "The server draft changed unexpectedly. Your local outline is unchanged." ) );
			return;
		}
		if ( _phase != "ready" )
		{
			_phase = "ready";
			_next = RealTime.Now + ActionGap;
			return;
		}
		if ( !_adding && _view.Count > _prefix )
		{
			_phase = "undo";
			_expected = _view.Count - 1;
			Status = SuperuserLocale.Text( "Replacing outline" ) + "  " + (_view.Count - _prefix);
			Deadline();
			net.AreaAction( "undo", Vector3.Zero );
			return;
		}
		if ( _view.Count < _target.Count )
		{
			_phase = "point";
			_expected = _view.Count + 1;
			_adding = true;
			Status = SuperuserLocale.Text( "Sending point" ) + "  " + _expected + " / " + _target.Count;
			Deadline();
			net.AreaAction( "point", Point( _target, _expected - 1 ) );
			return;
		}
		if ( _world )
		{
			Handoff = _view;
			Finished = true;
			return;
		}
		// The menu command invokes the same host Finish as the reload key, with a correlated answer.
		_phase = "save";
		Status = SuperuserLocale.Text( "Saving on the server..." );
		Deadline();
		_request = _data.Run( "area save" );
	}
}
