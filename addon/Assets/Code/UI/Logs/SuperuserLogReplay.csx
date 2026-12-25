/// <summary>
/// A review is a menu layer: closing or pressing Escape reveals the exact Logs window and scroll position beneath it.
/// Only Watch requests evidence. A loaded clip opens paused; no row binding, refresh or rewatch requests a page.
/// </summary>
public sealed class SuperuserLogReplay : Sandbox.UI.Panel
{
	const string ClipList = "canticheat.clip";
	const float Timeout = 9f;
	Sandbox.UI.Panel _origin;
	SuperuserMenuRoot _root;
	SuperuserLayer _layer;
	Scene _scene;
	SuperuserMenuPage _page;
	SuperuserReplayClip _clip;
	SuperuserReplayClip _loading;
	SuperuserReplayClip _subject;
	Sandbox.UI.Panel _heading;
	SuperuserButton _jump;
	int _incident;
	int _part;
	string _map;
	float _checkAt;
	SuperuserReplayView _view;
	Sandbox.UI.Panel _stage;
	Sandbox.UI.Panel _bar;
	SuperuserStatusMark _message;
	Sandbox.UI.Label _weapon;
	Sandbox.UI.Label _pose;
	SuperuserButton _play;
	SuperuserSlider _timeline;
	float _speed = 1f;
	bool _playing;
	int _frame = -1;
	string _unarmed;
	string _dead;
	string _crouch;
	string _air;
	string _aiming;

	string _permission;
	static bool Allowed( SuperuserMenuRoot root, string permission ) => root is not null && root.IsValid() && root.IsOpen
		&& root.Data.Has( SuperuserPermissions.AuditRead ) && root.Data.Has( permission );

	public static void Watch( Sandbox.UI.Panel origin, string clipId )
	{
		if ( origin is null || !origin.IsValid() || string.IsNullOrEmpty( clipId )
			|| clipId.Length > SuperuserMenuQuery.MostSearch || clipId != clipId.Trim() ) return;
		var viewer = Open( origin, "canticheat.view" );
		if ( viewer is not null ) viewer.Request( clipId, 0 );
	}

	// Already authorized, privately delivered host recording. It never enters a public menu cache.
	public static bool Play( SuperuserMenuRoot root, string permission, JsonObject item )
	{
		if ( !Allowed( root, permission ) ) return false;
		// The host only sends a clip of the map it is on. A client can know that map by another name.
		var map = SuperuserMenuHostRows.Text( item, "map" );
		var clip = SuperuserReplayClip.Read( item, map );
		if ( clip is null || clip.Duration <= 0 || !clip.AddActors( item, map ) ) return false;
		var viewer = Open( root, permission );
		if ( viewer is null ) return false;
		viewer._map = SuperuserReplayMap.Key( Game.ActiveScene );
		viewer._message.Loading( false );
		viewer.Present( clip );
		return true;
	}

	static SuperuserLogReplay Open( Sandbox.UI.Panel origin, string permission )
	{
		var root = SuperuserMenuSections.Root( origin );
		if ( !Allowed( root, permission ) ) return null;
		foreach ( var child in root.Children )
			if ( child is SuperuserLayer open && !open.IsClosing && open.HasClass( "replay-layer" ) ) return null;
		var layer = SuperuserLayer.Open( origin, false );
		layer.AddClass( "replay-layer" );
		layer.ScrimCloses = false;
		layer.RememberFocus();
		var viewer = layer.AddChild( new SuperuserLogReplay( origin, root, layer ) );
		System.Action closed = viewer.Stop;
		layer.Closed = closed;
		viewer._permission = permission;
		return viewer;
	}

	SuperuserLogReplay( Sandbox.UI.Panel origin, SuperuserMenuRoot root, SuperuserLayer layer )
	{
		_origin = origin;
		_root = root;
		_layer = layer;
		_scene = Game.ActiveScene;
		StyleSheet.Load( "Code/UI/Logs/SuperuserLogReplay.scss" );
		AddClass( "log-replay" );
		_stage = AddChild<Sandbox.UI.Panel>( "replay-stage" );
		_bar = AddChild<Sandbox.UI.Panel>( "replay-bar" );
		_bar.AddClass( "hidden" );
		var heading = AddChild<Sandbox.UI.Panel>( "replay-heading" );
		_heading = heading;
		heading.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "REPLAY" ), "replay-tag" ) );
		_message = SuperuserStatusMark.Waiting( heading, "replay-name" );
		_message.Clip();
		_weapon = SuperuserText.Clip( heading.AddChild( new Sandbox.UI.Label( "" ) ) );
		_weapon.AddClass( "replay-weapon" );
		_pose = heading.AddChild( new Sandbox.UI.Label( "" ) );
		_pose.AddClass( "replay-pose" );
		System.Action close = layer.Close;
		var exit = AddChild( new SuperuserButton( SuperuserLocale.Text( "Close" ), "secondary", close ) );
		exit.AddClass( "replay-close" );
		exit.Tooltip = "Esc";
		AcceptsFocus = true;
	}

	void Request( string clipId, int part )
	{
		_part = part;
		Focus();
		var query = new SuperuserMenuQuery();
		query.List = ClipList;
		query.Key = clipId;
		query.Page = part;
		_page = _root.Data.Page( query );
	}

	void DropPage()
	{
		if ( _page is null ) return;
		_root.Data.ForgetPages( ClipList );
		_page = null;
	}

	void Stop()
	{
		// Layer exits normally fade. On revocation, not even that final frame should expose a name or image.
		Style.Display = Sandbox.UI.DisplayMode.None;
		DropPage();
		_playing = false;
		_clip = null;
	}

	public override void OnDeleted()
	{
		DropPage();
		base.OnDeleted();
	}

	public override void Tick()
	{
		base.Tick();
		if ( _layer.IsClosing ) return;
		if ( !Allowed( _root, _permission ) || !_origin.IsValid() || SuperuserMenuSections.Root( _origin ) != _root
			|| _scene is null || !_scene.IsValid() || Game.ActiveScene != _scene )
		{
			_layer.Close();
			return;
		}
		if ( _page is not null ) Receive();
		if ( _clip is null ) return;
		if ( RealTime.Now >= _checkAt )
		{
			_checkAt = RealTime.Now + 1f;
			if ( _map != SuperuserReplayMap.Key( _scene ) )
			{
				_layer.Close();
				return;
			}
		}
		if ( _playing )
		{
			if ( _timeline.IsDragging || _timeline.HasClass( "typing" ) ) Playing( false );
			else
			{
				_clip.Seek( _clip.Time + RealTime.Delta * _speed );
				if ( _clip.Time >= _clip.Duration ) Playing( false );
				// The slider's number is only a clock. Draw movement at full rate without formatting text every frame.
				if ( !_playing || _clip.Time - _timeline.Value >= 0.05f ) _timeline.Set( _clip.Time, false );
			}
		}
		_view.Present();
		var subject = _view.Following.Clip;
		if ( _frame != subject.Frame || _subject != subject ) UpdateFrame( _view.Following );
	}

	void Receive()
	{
		var page = _page;
		if ( page.State == "pending" && RealTime.Now - page.AskedAt < Timeout && _root.Data.Pages().IndexOf( page ) >= 0 ) return;
		DropPage();
		_message.Loading( false );
		if ( page.State != "ok" || page.Items.Count != 1 || page.Count != 1 || page.Pages != 1 )
		{
			_message.Text = SuperuserLocale.Text( "This replay is no longer available." );
			return;
		}
		var item = page.Items[0] as JsonObject;
		_map = SuperuserReplayMap.Key( _scene );
		_checkAt = RealTime.Now + 1f;
		var key = SuperuserMenuHostRows.Text( item, "map" );
		if ( key != "" && key != _map && item["here"]?.ToString() != "true" )
		{
			_message.Text = SuperuserLocale.Text( "This replay was recorded on another map." );
			return;
		}
		if ( _part == 0 ) _loading = SuperuserReplayClip.Read( item, key );
		if ( _loading is null || !_loading.AddActors( item, key ) )
		{
			_message.Text = SuperuserLocale.Text( "The replay data could not be read." );
			return;
		}
		if ( item["next"] is not null )
		{
			var next = item["next"].GetValue<int>();
			if ( next <= _part || next > 32 )
			{
				_message.Text = SuperuserLocale.Text( "The replay data could not be read." );
				return;
			}
			_message.Loading( true );
			Request( page.Query.Key, next );
			return;
		}
		Present( _loading );
		_loading = null;
	}

	void Present( SuperuserReplayClip clip )
	{
		_clip = clip;
		_view = _stage.AddChild( new SuperuserReplayView( _scene, _clip ) );
		_bar.RemoveClass( "hidden" );
		_message.Text = _clip.Name;
		if ( _clip.Partial )
		{
			var partial = _heading.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Partial" ), "shot" ) );
			partial.Tooltip = SuperuserLocale.Text( "Some participants could not fit in this recording." );
		}
		_unarmed = SuperuserLocale.Text( "Unarmed" );
		_dead = SuperuserLocale.Text( "Dead" );
		_crouch = SuperuserLocale.Text( "Crouched" );
		_air = SuperuserLocale.Text( "Airborne" );
		_aiming = SuperuserLocale.Text( "Aiming" );
		BuildControls();
	}

	void BuildControls()
	{
		var tools = _bar.AddChild<Sandbox.UI.Panel>( "replay-tools" );
		if ( _clip.Others.Count > 0 )
		{
			var follow = tools.AddChild( new SuperuserDropdown() );
			follow.Add( "0", SuperuserLocale.Text( "Subject" ) + "  /  " + _clip.Name );
			for ( int i = 0; i < _clip.Others.Count; i++ )
			{
				var other = _clip.Others[i];
				follow.Add( (i + 1).ToString(), SuperuserLocale.Text( other.Victim ? "Victim" : "Nearby" ) + "  /  " + other.Name );
			}
			follow.Set( "0", false );
			System.Action<string> chosen = id => { _view.Follow( int.Parse( id ) ); };
			follow.Changed = chosen;
		}
		SuperuserButton wire = null;
		System.Action flip = () => { wire.SetClass( "active", !wire.HasClass( "active" ) ); _view.Wire( wire.HasClass( "active" ) ); };
		wire = tools.AddChild( new SuperuserButton( SuperuserLocale.Text( "Wireframe" ), "ghost", flip ) );
		tools.AddChild<Sandbox.UI.Panel>( "replay-spacer" );
		if ( _clip.Incidents.Length > 0 )
		{
			System.Action previous = () => { Jump( -1 ); };
			System.Action next = () => { Jump( 1 ); };
			System.Action seekFlag = () => { Jump( 0 ); };
			if ( _clip.Incidents.Length > 1 ) tools.AddChild( new SuperuserIconButton( "chevron-left", SuperuserLocale.Text( "Previous incident" ), "", previous ) );
			_jump = tools.AddChild( new SuperuserButton( "", "secondary", seekFlag ) );
			_jump.AddClass( "replay-incident" );
			_jump.Tooltip = SuperuserLocale.Text( "Jump to the recorded incident" );
			if ( _clip.Incidents.Length > 1 ) tools.AddChild( new SuperuserIconButton( "chevron-right", SuperuserLocale.Text( "Next incident" ), "", next ) );
			Incident();
		}
		else tools.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "No marked incidents" ), "replay-pose" ) );
		var row = _bar.AddChild<Sandbox.UI.Panel>( "replay-controls" );
		System.Action toggle = Toggle;
		_play = row.AddChild( new SuperuserButton( SuperuserLocale.Text( "Play" ), "primary", toggle ) );
		_play.AddClass( "replay-play" );
		_timeline = row.AddChild( new SuperuserSlider() );
		_timeline.AddClass( "reduce-motion" );
		_timeline.Max = _clip.Duration;
		_timeline.Step = 0.01f;
		_timeline.Decimals = 2;
		_timeline.Unit = " s";
		_timeline.Set( 0f, false );
		System.Action<float> seek = Seek;
		_timeline.Changed = seek;
		_timeline.Tooltip = SuperuserLocale.Text( "Drag to seek, or use the arrow keys. Home and End jump to the ends." );
		row.AddChild( new Sandbox.UI.Label( "/ " + _clip.Duration.ToString( "0.00" ) + " s" ) ).AddClass( "replay-time" );
		var speed = row.AddChild( new SuperuserSegmented() );
		speed.Add( "quarter", "0.25×", "", SuperuserLocale.Text( "Quarter speed" ) );
		speed.Add( "half", "0.5×", "", SuperuserLocale.Text( "Half speed" ) );
		speed.Add( "normal", "1×", "", SuperuserLocale.Text( "Normal speed" ) );
		speed.Set( "normal", false );
		System.Action<string> change = value => { _speed = value == "quarter" ? 0.25f : value == "half" ? 0.5f : 1f; };
		speed.Changed = change;
		if ( _clip.Duration == 0f )
		{
			_play.SetEnabled( false, SuperuserLocale.Text( "Only one instant was recorded." ) );
			_timeline.AddClass( "disabled" );
			speed.AddClass( "disabled" );
			_view.Focus();
		}
		else _play.Focus();
		var legend = _bar.AddChild<Sandbox.UI.Panel>( "replay-legend" );
		legend.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Trail" ), "trail" ) );
		legend.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Velocity" ), "velocity" ) );
		legend.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Aim" ), "aim" ) );
		var snap = legend.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Aim snap" ), "snap" ) );
		snap.Tooltip = SuperuserLocale.Text( "More than 35° between samples within 150 ms. A visual guide, not a verdict." );
		legend.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Shot" ), "shot" ) );
		legend.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Hit" ), "hit" ) );
		if ( _clip.Props.Times.Length > 0 ) legend.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Physgun" ), "grab" ) );
		legend.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Live map / Drag to orbit" ), "orbit" ) );
		if ( _clip.Duration <= 0f ) return;
		for ( int i = 1; i < _clip.Times.Length; i++ )
			if ( _clip.Snaps[i] ) Mark( _clip.Times[i], "snap" );
		// A burst shares one tick on the track; still draw every recorded path in the viewport.
		for ( int i = 0; i < _clip.Shots.Length; i++ )
		{
			var hit = _clip.Hits[i];
			while ( i + 1 < _clip.Shots.Length && _clip.Shots[i + 1] == _clip.Shots[i] )
			{
				i++;
				if ( _clip.Hits[i] ) hit = true;
			}
			Mark( _clip.Shots[i], hit ? "hit" : "shot" );
		}
		var props = _clip.Props;
		for ( int i = 0; i < props.Times.Length; i++ )
			if ( i == 0 || props.States[i] != props.States[i - 1] || props.Objects[i] != props.Objects[i - 1] ) Mark( props.Times[i], "grab" );
		for ( int i = 0; i < _clip.Incidents.Length; i++ ) Mark( _clip.Incidents[i], "incident" );
	}

	void Incident()
	{
		_jump.Text = SuperuserLocale.Text( "Incident" ) + " " + (_incident + 1) + "/" + _clip.Incidents.Length
			+ "   " + _clip.Checks[_incident] + "   " + _clip.Incidents[_incident].ToString( "0.00" ) + " s";
	}

	void Jump( int step )
	{
		var count = _clip.Incidents.Length;
		_incident = (_incident + step + count) % count;
		Incident();
		Seek( _clip.Incidents[_incident] );
		_timeline.Set( _clip.Time, false );
	}

	void Mark( float time, string kind )
	{
		var mark = _timeline.Bar.AddChild<Sandbox.UI.Panel>( "replay-mark" );
		mark.AddClass( kind );
		if ( kind == "incident" ) mark.AddChild<Sandbox.UI.Panel>( "flag-head" );
		mark.Style.Left = Sandbox.UI.Length.Percent( time * 100f / _clip.Duration );
	}

	void UpdateFrame( SuperuserReplayParticipant person )
	{
		_subject = person.Clip;
		_frame = _subject.Frame;
		_message.Text = _subject.Name;
		var weapon = _subject.Weapons[_frame];
		var flags = _subject.Flags[_frame];
		var props = _subject.Props;
		var gun = _subject.Weapon;
		var standIn = gun.Visible && !person.Actor.WeaponRendered && (flags & 4) == 0;
		_weapon.Text = (weapon == "" ? _unarmed : weapon) + (standIn ? "  /  " + SuperuserLocale.Text( "Outline" ) : "");
		_weapon.Tooltip = gun.Visible ? gun.Source : weapon;
		_pose.Text = (flags & 4) != 0 ? _dead : props.Visible ? SuperuserLocale.Text( props.Holding ? "Holding" : props.Frozen ? "Frozen" : "Released" )
			: (flags & 8) != 0 ? _aiming : (flags & 1) != 0 ? _crouch : (flags & 2) == 0 ? _air : "";
		if ( props.Visible && !person.Prop.ModelRendered ) _pose.Text += "  /  " + SuperuserLocale.Text( "Stand-in" );
		_pose.Tooltip = props.Visible ? props.Source : "";
	}

	void Toggle()
	{
		if ( _clip is null ) return;
		if ( !_playing && _clip.Time >= _clip.Duration ) _clip.Seek( 0f );
		Playing( !_playing );
		_timeline.Set( _clip.Time, false );
	}

	void Seek( float time )
	{
		if ( _clip is null ) return;
		_clip.Seek( time );
		Playing( false );
	}

	void Playing( bool playing )
	{
		_playing = playing;
		_play.Text = playing ? SuperuserLocale.Text( "Pause" ) : _clip.Time >= _clip.Duration ? SuperuserLocale.Text( "Replay" ) : SuperuserLocale.Text( "Play" );
	}
}
