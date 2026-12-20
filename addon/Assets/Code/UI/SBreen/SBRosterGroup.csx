public sealed class SBRosterGroup : Sandbox.UI.Panel
{
	public int Count;
	public bool Present;
	public bool Folded;
	Sandbox.UI.Label _icon;
	Sandbox.UI.Label _caption;
	Sandbox.UI.Label _count;
	int _shown = -1;
	bool _closed;

	public SBRosterGroup( string key, System.Action<string> toggle )
	{
		AddClass( "sb-score-group" );
		_icon = SuperuserIcons.Add( this, "chevron-down" );
		_caption = SBScoreboard.Literal( this, "sb-score-group-name", "" );
		_count = AddChild( new Sandbox.UI.Label( "", "sb-score-group-count" ) );
		System.Action click = () => toggle( key );
		AddEventListener( "onclick", click );
	}

	public void Caption( string title )
	{
		if ( _caption.Text != title ) _caption.Text = title;
	}

	public void Refresh()
	{
		if ( _shown != Count )
		{
			_shown = Count;
			SetClass( "hidden", Count == 0 );
			_count.Text = Count.ToString();
		}
		if ( _closed == Folded ) return;
		_closed = Folded;
		SuperuserIcons.Set( _icon, Folded ? "chevron-right" : "chevron-down" );
	}
}
