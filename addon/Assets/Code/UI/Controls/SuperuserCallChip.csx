/// <summary>A display of a module-reported operation. Time estimates never produce a success state.</summary>
public sealed class SuperuserCallChip : Sandbox.UI.Panel
{
	Sandbox.UI.Panel _progress;
	Sandbox.UI.Label _timer;
	float _start;
	float _expected;
	float _next;
	int _shown = -1;
	int _width = -1;
	bool _running;

	public void Show( string label, string argument, string status, string icon, float expectedMs, float elapsedMs, bool timer )
	{
		AddClass( "call-chip" );
		_running = status == "running";
		var done = status == "done";
		var failed = status == "error";
		AddClass( _running ? "running" : done ? "done" : failed ? "error" : "idle" );
		_expected = expectedMs / 1000f;
		_start = RealTime.Now - elapsedMs / 1000f;
		if ( _running ) _progress = AddChild<Sandbox.UI.Panel>( "call-fill" );
		SuperuserIcons.Add( this, failed ? "close" : done ? "check" : SuperuserIcons.Glyph( icon ) == "" ? "code" : icon );
		SuperuserText.Clip( AddChild( new Sandbox.UI.Label( label, "call-title" ) ) );
		SuperuserText.Clip( AddChild( new Sandbox.UI.Label( argument, "call-argument" ) ) );
		if ( timer && (_running || elapsedMs > 0f) ) _timer = AddChild( new Sandbox.UI.Label( "", "call-time" ) );
		RenderTime( elapsedMs / 1000f );
	}

	public override void Tick()
	{
		base.Tick();
		if ( !_running || RealTime.Now < _next ) return;
		_next = RealTime.Now + 0.05f;
		RenderTime( RealTime.Now - _start );
	}

	void RenderTime( float elapsed )
	{
		var tenths = (int)(elapsed * 10f);
		if ( _timer is not null && tenths != _shown )
		{
			_shown = tenths;
			_timer.Text = (tenths / 10) + "." + (tenths % 10) + "s";
		}
		if ( !_running || _width == 95 ) return;
		var width = (int)MathF.Min( 95f, elapsed * 100f / _expected );
		if ( width == _width ) return;
		_width = width;
		_progress.Style.Width = Sandbox.UI.Length.Percent( width );
	}
}
