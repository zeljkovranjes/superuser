/// <summary>Ten reusable segments. A reserve-only weapon has no meaningful maximum, so only display its count.</summary>
public sealed class SBHudMeter : Sandbox.UI.Panel
{
	Sandbox.UI.Label _count;
	Sandbox.UI.Panel _rail;
	Sandbox.UI.Panel[] _marks = new Sandbox.UI.Panel[10];
	int _value = -1;
	int _maximum;
	int _reserve;
	int _secondary;
	int _filled;

	public SBHudMeter( string caption )
	{
		AddClass( "superuser-hud-card" );
		Style.PointerEvents = PointerEvents.None;
		Style.FlexDirection = FlexDirection.Column;
		Style.Width = Length.Pixels( caption == "AMMO" ? 192 : 128 );
		Style.MarginRight = Length.Pixels( 6 );
		var row = AddChild<Sandbox.UI.Panel>();
		row.Style.Width = Length.Percent( 100 );
		row.Style.AlignItems = Align.Center;
		row.Style.PointerEvents = PointerEvents.None;
		var title = SBHudScreen.Words( row, caption );
		title.AddClass( "superuser-kbd" );
		title.Style.MarginRight = Length.Pixels( 6 );
		_count = SuperuserText.Clip( SBHudScreen.Words( row, "" ) );
		_count.Style.FontSize = Length.Pixels( 17 );
		_count.Style.FontWeight = 700;
		_rail = AddChild<Sandbox.UI.Panel>();
		_rail.Style.Width = Length.Percent( 100 );
		_rail.Style.Height = Length.Pixels( 5 );
		_rail.Style.PointerEvents = PointerEvents.None;
		var accent = SuperuserUiSystem.Current().Aurora.Accent;
		for ( int i = 0; i < _marks.Length; i++ )
		{
			var mark = _rail.AddChild<Sandbox.UI.Panel>();
			mark.Style.PointerEvents = PointerEvents.None;
			mark.Style.FlexGrow = 1;
			mark.Style.BackgroundColor = accent;
			mark.Style.Opacity = 0.16f;
			if ( i > 0 ) mark.Style.MarginLeft = Length.Pixels( 2 );
			_marks[i] = mark;
		}
	}

	public void Present( bool show, int value, int maximum, int reserve, int secondary )
	{
		SBHudScreen.Show( this, show );
		if ( !show ) return;
		value = Math.Max( 0, value );
		if ( value == _value && maximum == _maximum && reserve == _reserve && secondary == _secondary ) return;
		_value = value;
		_maximum = maximum;
		_reserve = reserve;
		_secondary = secondary;
		_count.Text = value.ToString() + (reserve >= 0 ? " / " + reserve : "") + (secondary >= 0 ? " + " + secondary : "");
		SBHudScreen.Show( _rail, maximum > 0 );
		var filled = SBHudState.Filled( value, maximum );
		for ( var i = Math.Min( _filled, filled ); i < Math.Max( _filled, filled ); i++ ) _marks[i].Style.Opacity = i < filled ? 1f : 0.16f;
		_filled = filled;
	}
}
