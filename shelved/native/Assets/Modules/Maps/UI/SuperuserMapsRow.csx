/// <summary>One pooled grid card. Selecting it opens the preview; only the dialog can request a map change.</summary>
public sealed class SuperuserMapsRow : Sandbox.UI.Panel
{
	System.Action _open;
	System.Func<string, bool> _move;
	public SuperuserMapsDetail Detail { get; private set; }

	public SuperuserMapsRow( System.Action<SuperuserMapsInfo> open, System.Action<SuperuserMapsInfo> favourite, System.Func<string, bool> move )
	{
		AddClass( "maps-row hidden" );
		AcceptsFocus = true;
		_move = move;
		_open = () => { open( Detail.Map ); };
		System.Action toggle = () => { favourite( Detail.Map ); };
		Detail = AddChild( new SuperuserMapsDetail( _open, toggle ) );
	}

	public void Show( SuperuserMapsInfo map, SuperuserMapsSeen seen, bool mayFavourite )
	{
		SetClass( "hidden", map is null );
		Detail.Show( map, seen, mayFavourite );
	}

	protected override void OnClick( Sandbox.UI.MousePanelEvent e )
	{
		base.OnClick( e );
		e.StopPropagation();
		Focus();
		_open();
	}

	public override void OnButtonTyped( Sandbox.UI.ButtonEvent e )
	{
		var key = e.Button.ToLowerInvariant();
		if ( key == "enter" || key == "pad_enter" || key == "space" )
		{
			e.StopPropagation = true;
			_open();
			return;
		}
		if ( _move( key ) )
		{
			e.StopPropagation = true;
			return;
		}
		base.OnButtonTyped( e );
	}
}
