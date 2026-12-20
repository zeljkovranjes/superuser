/// <summary>Rolling host-only tracks owned by one module. Capture never grants moderation authority.</summary>
public sealed class SBEvidenceRecorder
{
	SBInstance _script;
	List<SBEvidenceTrack> _tracks = new List<SBEvidenceTrack>();
	SuperuserGameAdapter _adapter;
	SBWorldSignalGame _game;
	Scene _scene;

	public SBEvidenceRecorder( SBInstance script ) { _script = script; }

	bool Current( SBEvidenceTrack track ) => _script.Enabled( track.Gate ) && SBEvidence.Visible( _script.State, track.Target ) == track.Player;

	SBEvidenceTrack Find( string target )
	{
		for ( int i = 0; i < _tracks.Count; i++ )
		{
			var track = _tracks[i];
			if ( track.Target != target ) continue;
			if ( Current( track ) ) return track;
			_tracks.RemoveAt( i );
			break;
		}
		return null;
	}

	void Bind( SuperuserHost host )
	{
		if ( _scene == host.Scene && _adapter == host.Adapter ) return;
		_tracks.Clear();
		_scene = host.Scene;
		_adapter = host.Adapter;
		_game = _adapter?.ScriptWorld();
	}

	public void Tick( SuperuserHost host )
	{
		if ( _tracks.Count == 0 ) return;
		Bind( host );
		var now = RealTime.NowDouble;
		for ( int i = _tracks.Count - 1; i >= 0; i-- )
		{
			var track = _tracks[i];
			if ( now < track.Next ) continue;
			if ( !Current( track ) ) { _tracks.RemoveAt( i ); continue; }
			track.Sample( host, _game, now, false );
		}
	}

	public SBValue Call( SuperuserHost host, string name, List<SBValue> args )
	{
		Bind( host );
		var target = SBDataValue.Handle( args[0] );
		var track = Find( target );
		var now = RealTime.NowDouble;
		if ( name == "replay.frames" ) return SBDataValue.Int( track is null ? 0 : track.Recent( now ) );
		if ( name == "replay.record" )
		{
			if ( args[1].Text != "true" )
			{
				for ( int i = 0; i < _tracks.Count; i++ )
					if ( _tracks[i].Target == target ) { _tracks.RemoveAt( i ); return SBDataValue.Bool( true ); }
				return SBDataValue.Bool( false );
			}
			if ( track is not null ) return SBDataValue.Bool( true );
			var player = SBEvidence.Visible( _script.State, target );
			if ( _adapter is null || player is null || player.IsHost || _tracks.Count >= 64 ) return SBDataValue.Bool( false );
			track = new SBEvidenceTrack { Player = player, Target = target, Gate = _script.Gate };
			_tracks.Add( track );
			track.Sample( host, _game, now, false );
			return SBDataValue.Bool( true );
		}
		if ( track is null ) return SBDataValue.Bool( false );
		if ( name == "replay.trace" ) return SBDataValue.Bool( track.Trace( now, args[1].Text, args[2].Text, args[3].Text == "true" ) );
		if ( name == "replay.marker" ) return SBDataValue.Bool( track.Mark( now, args[1].Text ) );
		if ( name == "replay.death" ) return SBDataValue.Bool( track.Sample( host, _game, now, true ) );
		if ( name == "replay.wound" )
		{
			var source = SBEvidence.Visible( _script.State, SBDataValue.Handle( args[1] ) );
			if ( source is null || source == track.Player ) return SBDataValue.Bool( false );
			track.Wound( now, source.Id );
			return SBDataValue.Bool( true );
		}
		throw new Exception( "Unknown gameplay recording operation." );
	}

	public bool Save( SBEvidenceJournal journal, SuperuserHost host, JsonObject row, List<SBValue> args, int offset )
	{
		Bind( host );
		var radius = args.Count > offset ? (float)SuperuserArgumentParser.ReadNumber( args[offset].Text ) : 0f;
		if ( radius < 0 || radius > 65536 || row is null || SBEvidenceJournal.Current( row ) ) return false;
		var track = Find( SBEvidenceJournal.Get( row, "target" ) );
		var now = RealTime.NowDouble;
		if ( track is null || track.Recent( now ) < 2 || !journal.ReserveClip() ) return false;
		var map = SuperuserReplayMap.Key( host.Scene );
		if ( map == "" || map.Length > 512 ) return false;
		var payload = new JsonObject();
		var clip = track.Freeze( now );
		payload["clip"] = clip;
		payload["name"] = JsonValue.Create( SBChatText.Clean( track.Player.DisplayName, 64 ) );
		payload["map"] = JsonValue.Create( map );
		var actors = new JsonArray();
		payload["actors"] = actors;
		var budget = SBEvidenceTransfer.Maximum - payload.ToJsonString().Length - 1024;
		var partial = false;
		for ( int pass = 0; pass < 2; pass++ )
		{
			foreach ( var other in _tracks )
			{
				if ( track.Player == other.Player || !Current( other ) ) continue;
				var victim = other.HurtBy( track.Player.Id, track.Start );
				var involved = victim || track.HurtBy( other.Player.Id, track.Start );
				if ( involved != (pass == 0) || !involved && !track.Near( other, now, radius ) ) continue;
				if ( actors.Count >= 32 || budget < 1024 ) { partial = true; break; }
				var sample = other.Freeze( now );
				if ( sample is null ) continue;
				var actor = new JsonObject();
				actor["target"] = JsonValue.Create( other.Target );
				actor["name"] = JsonValue.Create( SBChatText.Clean( other.Player.DisplayName, 64 ) );
				actor["offset"] = JsonValue.Create( (float)(other.Start - track.Start) );
				actor["victim"] = JsonValue.Create( victim );
				actor["clip"] = sample;
				budget -= actor.ToJsonString().Length + 1;
				if ( budget < 0 ) { partial = true; break; }
				actors.Add( actor );
			}
		}
		if ( partial ) clip["partial"] = JsonValue.Create( true );
		return journal.SaveClip( row, payload );
	}
}
