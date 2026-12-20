/// <summary>Fixed hit boxes. Only the faces lift, so the dock never steals a neighbor's pointer.</summary>
public sealed class SuperuserDock : Sandbox.UI.Panel
{
	List<Sandbox.UI.Panel> _tiles = new List<Sandbox.UI.Panel>();
	int _hot = -1;

	public SuperuserDock()
	{
		AddClass( "superuser-dock" );
	}

	public void Item( string icon, string label, System.Action click )
	{
		var button = AddChild( new SuperuserButton( label, "dock-tile", click ) );
		var slot = _tiles.Count;
		System.Action focus = () => Lift( slot );
		button.AddEventListener( "onfocus", focus );
		_tiles.Add( button );
		var face = button.AddChild<Sandbox.UI.Panel>( "dock-face" );
		SuperuserIcons.Add( face, SuperuserIcons.Glyph( icon ) == "" ? "module" : icon );
		button.SetChildIndex( face, 0 );
	}

	void Lift( int index )
	{
		if ( _hot == index ) return;
		_hot = index;
		for ( var i = 0; i < _tiles.Count; i++ )
		{
			_tiles[i].SetClass( "raised", index == i );
			_tiles[i].SetClass( "near", index >= 0 && Math.Abs( index - i ) == 1 );
		}
	}

	public override void Tick()
	{
		base.Tick();
		if ( HasHovered || _hot >= 0 )
		{
			for ( var i = 0; i < _tiles.Count; i++ ) if ( _tiles[i].HasHovered ) { Lift( i ); return; }
			for ( var i = 0; i < _tiles.Count; i++ ) if ( _tiles[i].HasFocus ) { Lift( i ); return; }
		}
		Lift( -1 );
	}
}
