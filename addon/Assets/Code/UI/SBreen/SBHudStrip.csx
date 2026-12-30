/// <summary>Reuse the theme's quiet status strip. Text, progress and the remaining time are independent of input.</summary>
public sealed class SBHudStrip : Sandbox.UI.Panel
{
	Sandbox.UI.Label _source;
	Sandbox.UI.Label _title;
	Sandbox.UI.Label _body;
	Sandbox.UI.Label _timer;
	Sandbox.UI.Panel _track;
	Sandbox.UI.Panel _fill;
	SBHudPacket _last;
	int _seconds;

	public SBHudStrip( bool banner )
	{
		AddClass( "superuser-hud-card" );
		Style.PointerEvents = PointerEvents.None;
		Style.MarginBottom = Length.Pixels( 8 );
		if ( !banner )
		{
			_source = Source( this );
			_body = SuperuserText.Clamp( SBHudScreen.Words( this, "" ), 3, 20f );
			_body.AddClass( "hud-card-text" );
			return;
		}
		Style.Width = Length.Percent( 100 );
		Style.FlexDirection = FlexDirection.Column;
		var row = AddChild<Sandbox.UI.Panel>();
		row.Style.Width = Length.Percent( 100 );
		row.Style.AlignItems = Align.Center;
		row.Style.PointerEvents = PointerEvents.None;
		_source = Source( row );
		_source.Style.MarginRight = Length.Pixels( 8 );
		_title = SuperuserText.Clip( SBHudScreen.Words( row, "" ) );
		_title.Style.FontSize = Length.Pixels( 17 );
		_title.Style.FontWeight = 700;
		_title.Style.FlexGrow = 1;
		_timer = SBHudScreen.Words( row, "" );
		_timer.AddClass( "superuser-kbd" );
		_body = SuperuserText.Clamp( SBHudScreen.Words( this, "" ), 5, 20f );
		_body.Style.Width = Length.Percent( 100 );
		_body.Style.WhiteSpace = WhiteSpace.Normal;
		_track = AddChild<Sandbox.UI.Panel>();
		_track.Style.PointerEvents = PointerEvents.None;
		_track.Style.Width = Length.Percent( 100 );
		_track.Style.Height = Length.Pixels( 4 );
		_track.Style.BackgroundColor = Color.White.WithAlpha( 0.12f );
		_fill = _track.AddChild<Sandbox.UI.Panel>();
		_fill.Style.PointerEvents = PointerEvents.None;
		_fill.Style.BackgroundColor = SuperuserUiSystem.Current().Aurora.Accent;
	}

	static Sandbox.UI.Label Source( Sandbox.UI.Panel parent )
	{
		var label = SuperuserText.Clip( SBHudScreen.Words( parent, "" ) );
		label.AddClass( "superuser-kbd" );
		label.Style.MaxWidth = Length.Pixels( 128 );
		return label;
	}

	public void Present( SBHudPacket packet )
	{
		if ( packet != _last )
		{
			_last = packet;
			SBHudScreen.Show( this, packet is not null );
			if ( packet is null ) return;
			_source.Text = packet.Module;
			_body.Text = packet.Text;
			if ( _title is not null )
			{
				_title.Text = packet.Title;
				SBHudScreen.Show( _track, packet.Value >= 0 );
				if ( packet.Value >= 0 ) _fill.Style.Width = Length.Percent( packet.Value );
			}
		}
		if ( packet is null || _timer is null ) return;
		var seconds = (int)Math.Ceiling( packet.Until - RealTime.NowDouble );
		if ( seconds == _seconds ) return;
		_seconds = seconds;
		_timer.Text = seconds + "s";
	}
}
