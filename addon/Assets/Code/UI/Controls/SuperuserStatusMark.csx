/// <summary>
/// Indeterminate work shows just the shared lattice. Measured progress and results keep their status mark.
/// </summary>
public sealed class SuperuserStatusMark : Sandbox.UI.Panel
{
	Sandbox.UI.Label _label;
	Sandbox.UI.Panel _ring;
	string _state = "";

	public SuperuserStatusMark( string text )
	{
		AddClass( "status-mark" );
		_label = AddChild( new Sandbox.UI.Label( text ) );
	}

	public string Text
	{
		get => _label.Text;
		set => _label.Text = value;
	}

	public void Clip()
	{
		SuperuserText.Clip( _label );
	}

	public static SuperuserStatusMark Waiting( Sandbox.UI.Panel parent, string classes )
	{
		var mark = parent.AddChild( new SuperuserStatusMark( "" ) );
		mark.AddClass( classes );
		mark.Loading( true );
		return mark;
	}

	public void Loading( bool running )
	{
		Show( running ? "running" : "", -1f, false );
	}

	public void Show( string state, float progress, bool strike )
	{
		if ( state != "done" && state != "failed" && state != "running" && state != "" ) state = "pending";
		var measured = state == "running" && progress >= 0f;
		var struck = strike && state == "done";
		if ( struck && _label.Parent == this )
		{
			var caption = AddChild<Sandbox.UI.Panel>( "status-caption" );
			_label.Parent = caption;
			caption.AddChild<Sandbox.UI.Panel>( "status-strike" );
		}
		SetClass( "struck", struck );
		if ( _state == state && !measured && !HasClass( "measured" ) ) return;
		_state = state;
		var busy = state == "running" && !measured;
		SuperuserLatticeLoader.SetBusy( this, busy );
		SetClass( "measured", measured );
		SetClass( "complete", state == "done" );
		SetClass( "failed", state == "failed" );
		SetClass( "pending-mark", state == "pending" );
		if ( _ring is not null ) _ring.DeleteChildren( true );
		if ( state == "" || busy ) return;
		if ( _ring is null )
		{
			_ring = AddChild<Sandbox.UI.Panel>( "status-ring" );
			SetChildIndex( _ring, 0 );
		}
		if ( state == "done" || state == "failed" ) SuperuserIcons.Add( _ring, state == "done" ? "check" : "close" );
		if ( state == "pending" || measured )
		{
			// The same eight ticks describe pending and determinate progress.
			for ( int i = 0; i < 8; i++ )
			{
				var tick = _ring.AddChild<Sandbox.UI.Panel>( "status-tick t" + i );
				tick.SetClass( "filled", measured && i < MathF.Round( progress * 8f ) );
			}
		}
	}
}
