/// <summary>Fixed-cost CSS motion, sampled twice a second. Never animate an individual panel from Tick.</summary>
public sealed class SBRosterParticles : Sandbox.UI.Panel
{
	double _start;
	int _frames;
	bool _paused;
	bool _reduced;

	public SBRosterParticles( Color ink )
	{
		_start = RealTime.NowDouble;
		AddClass( "sb-score-particles" );
		for ( int i = 0; i < 32; i++ )
		{
			var flake = AddChild<Sandbox.UI.Panel>( "sb-score-flake" );
			flake.SetClass( "extra", i >= 10 );
			flake.SetClass( "slow", i % 3 == 0 );
			flake.SetClass( "fast", i % 3 == 1 );
			flake.Style.BackgroundColor = ink;
			flake.Style.Left = Length.Percent( (i * 47 + 5) % 100 );
			flake.Style.Top = Length.Percent( (i * 31 + 11) % 108 );
			flake.Style.Set( "animation-delay", (i * 173 % 1900) + "ms" );
		}
	}

	public override void Tick()
	{
		base.Tick();
		_frames++;
		var now = RealTime.NowDouble;
		var elapsed = now - _start;
		if ( elapsed < 0.5 ) return;
		var fps = _frames / elapsed;
		_paused = SuperuserMotion.Calm( this ) || fps < (_paused ? 35 : 27);
		_reduced = fps < (_reduced ? 56 : 46);
		SetClass( "paused", _paused );
		SetClass( "reduced", _reduced );
		_start = now;
		_frames = 0;
	}
}
