/// <summary>A visual overlay, never a mouse owner. A captured game mouse uses displacement from the key press.</summary>
public sealed class SBChatTrayWheel : Sandbox.UI.Panel
{
	const float Radius = 142f;
	List<string> _slots;
	List<Sandbox.UI.Panel> _cells = new List<Sandbox.UI.Panel>();
	Sandbox.UI.Label _caption;
	Vector2 _origin;
	bool _quick;
	int _selected = -1;

	public SBChatTrayWheel( bool quick )
	{
		_quick = quick;
		_origin = Mouse.Position;
		_slots = SBChatTrayPrefs.Read().Wheel();
		AddClass( "sb-reactions" );
		Style.PointerEvents = Sandbox.UI.PointerEvents.None;
		var ring = AddChild<Sandbox.UI.Panel>( "sb-reaction-ring" );
		ring.Style.Width = Sandbox.UI.Length.Pixels( Radius * 2f );
		ring.Style.Height = Sandbox.UI.Length.Pixels( Radius * 2f );
		for ( int i = 0; i < _slots.Count; i++ )
		{
			var cell = ring.AddChild<Sandbox.UI.Panel>( "sb-reaction" );
			var angle = i * (2f * MathF.PI / SBEmotes.Slots);
			cell.Style.Left = Sandbox.UI.Length.Pixels( Radius - 28f + 102f * MathF.Sin( angle ) );
			cell.Style.Top = Sandbox.UI.Length.Pixels( Radius - 28f - 102f * MathF.Cos( angle ) );
			SBChatTray.DrawEmote( cell, _slots[i] );
			_cells.Add( cell );
		}
		_caption = ring.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Cancel" ), "sb-reaction-name" ) );
	}

	public string Aim()
	{
		var offset = (Mouse.Position - _origin) * ScaleFromScreen;
		if ( !_quick )
		{
			var rect = Box.Rect;
			var fromCenter = (Mouse.Position - new Vector2( rect.Left + rect.Width * 0.5f, rect.Top + rect.Height * 0.5f )) * ScaleFromScreen;
			// The handle can be right against a screen edge. Point at the ring instead of needing to drag offscreen.
			offset = offset.Length < 10f || fromCenter.Length > Radius + 20f ? Vector2.Zero : fromCenter;
		}
		var slot = SBEmotes.Direction( offset.x, offset.y );
		if ( slot != _selected )
		{
			if ( _selected >= 0 ) _cells[_selected].RemoveClass( "chosen" );
			_selected = slot;
			if ( slot >= 0 ) _cells[slot].AddClass( "chosen" );
			_caption.Text = slot < 0 ? SuperuserLocale.Text( "Cancel" ) : _slots[slot].Replace( "_", " " );
		}
		return slot < 0 ? "" : _slots[slot];
	}
}
