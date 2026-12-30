/// <summary>Two pooled labels nearest the reticle. Refresh candidates four times a second, but check visibility
/// against the current view before every draw. No through-wall, vanished, off-screen or stale pawn markers.</summary>
public sealed class SBHudLabels
{
	const int Slots = 2;
	const float Range = 512f;
	Sandbox.UI.Panel _root;
	SuperuserHost _host;
	SceneTrace _trace;
	double _refresh;
	Connection[] _players = new Connection[Slots];
	string[] _subjects = new string[Slots];
	PlayerController[] _bodies = new PlayerController[Slots];
	float[] _scores = new float[Slots];
	Sandbox.UI.Panel[] _tags = new Sandbox.UI.Panel[Slots];
	Sandbox.UI.Label[] _names = new Sandbox.UI.Label[Slots];
	Sandbox.UI.Label[] _badges = new Sandbox.UI.Label[Slots];
	SBStyledText[] _styles = new SBStyledText[Slots];
	Vector2[] _points = new Vector2[Slots];

	public SBHudLabels( Sandbox.UI.Panel root, SuperuserHost host )
	{
		_root = root;
		_host = host;
		_trace = host.Scene.Trace.WithoutTags( "trigger", "player" );
	}

	public void Hide()
	{
		for ( var i = 0; i < Slots; i++ ) if ( _tags[i] is not null ) SBHudScreen.Show( _tags[i], false );
	}

	static string Badge( SBHudState state, Guid player )
	{
		foreach ( var entry in state.Badges ) if ( entry.Subject == player ) return entry.Text;
		return "";
	}

	void Select( SBHudState state, SuperuserGameAdapter adapter, Vector3 from, Vector3 forward )
	{
		for ( var i = 0; i < Slots; i++ )
		{
			_players[i] = null;
			_bodies[i] = null;
			_scores[i] = 0f;
		}
		var checkedPlayers = 0;
		foreach ( var player in Connection.All )
		{
			if ( ++checkedPlayers > SuperuserArgumentParser.MaximumOnlinePlayers ) break;
			if ( player == Connection.Local || player.IsDedicatedServer || _host.Vanish.IsOnlineVanished( player ) ) continue;
			if ( _host.Vanish.Count > 0 && _host.Vanish.IsVanished( SuperuserHostState.PlayerId( player ) ) ) continue;
			var badge = Badge( state, player.Id );
			if ( badge == "" && !state.Names ) continue;
			var body = adapter.Body( player );
			if ( !body.IsValid() || !body.Active || body.WorldPosition.Distance( from ) > Range + 100f ) continue;
			var controller = body.Components.Get<PlayerController>( FindMode.EverythingInSelfAndDescendants );
			if ( !controller.IsValid() || !controller.Active ) continue;
			var to = controller.EyePosition - from;
			var score = Vector3.Dot( forward, to.Normal );
			if ( score < 0.8f || to.LengthSquared > Range * Range ) continue;
			if ( badge != "" ) score += 1f;
			if ( score <= _scores[1] ) continue;
			var index = 1;
			if ( score > _scores[0] )
			{
				_players[1] = _players[0];
				_bodies[1] = _bodies[0];
				_scores[1] = _scores[0];
				index = 0;
			}
			_players[index] = player;
			_bodies[index] = controller;
			_scores[index] = score;
		}
		for ( var i = 0; i < Slots; i++ )
		{
			if ( _players[i] is null ) continue;
			if ( _tags[i] is null ) Build( i );
			var name = SBChatText.Clean( _players[i].DisplayName, 48 );
			if ( _names[i].Text != name ) _names[i].Text = name;
			var id = SuperuserHostState.PlayerId( _players[i] );
			_subjects[i] = id;
			var labels = _host.PlayerTags;
			labels.Read( _host.Ranks );
			var source = labels.Source( id, false );
			if ( source != "" ) _styles[i].Show( source, labels.Ink( id ) );
			SBHudScreen.Show( _styles[i], source != "" );
		}
	}

	void Build( int i )
	{
		var tag = _root.AddChild<Sandbox.UI.Panel>( "superuser-hud-card" );
		tag.Style.PointerEvents = PointerEvents.None;
		tag.Style.Position = PositionMode.Absolute;
		tag.Style.Width = Length.Pixels( 224 );
		tag.Style.JustifyContent = Justify.Center;
		_tags[i] = tag;
		_badges[i] = SuperuserText.Clip( SBHudScreen.Words( tag, "" ) );
		_badges[i].Style.MaxWidth = Length.Percent( 46 );
		_badges[i].Style.FontColor = SuperuserUiSystem.Current().Aurora.Accent;
		_badges[i].Style.FontWeight = 700;
		_styles[i] = tag.AddChild( new SBStyledText() );
		_styles[i].Style.MaxWidth = Length.Percent( 44 );
		_names[i] = SuperuserText.Clip( SBHudScreen.Words( tag, "" ) );
	}

	public void Present( SBHudState state )
	{
		var camera = _host.Scene.Camera;
		var adapter = _host.Adapter;
		if ( !camera.IsValid() || !adapter.IsValid() ) { Hide(); return; }
		var from = camera.WorldPosition;
		var forward = camera.WorldRotation.Forward;
		var now = RealTime.NowDouble;
		if ( now >= _refresh )
		{
			_refresh = now + 0.25;
			Select( state, adapter, from, forward );
		}
		for ( int i = 0; i < Slots; i++ )
		{
			if ( _tags[i] is null ) continue;
			SBHudScreen.Show( _tags[i], Place( i, state, camera, from, forward ) );
		}
	}

	bool Place( int i, SBHudState state, CameraComponent camera, Vector3 from, Vector3 forward )
	{
		var body = _bodies[i];
		var player = _players[i];
		if ( player is null || (!player.IsActive && !player.IsHost) || !body.IsValid() || !body.Active
			|| body.Network.Owner != player || _host.Vanish.IsOnlineVanished( player ) || _host.Vanish.IsVanished( _subjects[i] ) ) return false;
		var badge = Badge( state, player.Id );
		if ( !state.Names && badge == "" ) return false;
		var head = body.EyePosition;
		var to = head - from;
		if ( to.LengthSquared > Range * Range || Vector3.Dot( forward, to ) <= 0 ) return false;
		var pixel = camera.PointToScreenPixels( head );
		if ( pixel.x < 0 || pixel.x > Screen.Width || pixel.y < 0 || pixel.y > Screen.Height || _trace.Ray( from, head ).Run().Hit ) return false;
		var point = pixel * _root.ScaleFromScreen;
		if ( (point - _points[i]).LengthSquared > 0.25f )
		{
			_points[i] = point;
			_tags[i].Style.Left = Length.Pixels( point.x - 112f );
			_tags[i].Style.Top = Length.Pixels( point.y - 80f );
		}
		if ( _badges[i].Text != badge ) _badges[i].Text = badge;
		SBHudScreen.Show( _badges[i], badge != "" );
		return true;
	}
}
