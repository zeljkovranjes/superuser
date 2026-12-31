/// <summary>One bounded, display-only row. Reuse slots when a callback changes their content or order.</summary>
public sealed class SBEditorStrip : Sandbox.UI.Panel
{
	List<Sandbox.UI.Panel> _slots = new List<Sandbox.UI.Panel>();
	List<Sandbox.UI.Label> _caps = new List<Sandbox.UI.Label>();
	List<Sandbox.UI.Label> _labels = new List<Sandbox.UI.Label>();
	int _used;
	public bool Started;

	public SBEditorStrip( string anchor )
	{
		AddClass( "superuser-hud-card editor-strip" );
		AddClass( anchor );
		AddClass( "hidden" );
	}

	public void Begin()
	{
		Started = false;
		_used = 0;
	}

	public void Put( string kind, string key, string text, string tone, Color tint )
	{
		if ( _used >= 16 ) throw new Exception( "Use at most 16 elements per editor strip." );
		if ( tone != "normal" && tone != "primary" && tone != "muted" && tone != "active" && tone != "mono" && tone != "disabled" )
			throw new Exception( "Unknown editor tone." );
		if ( _used == _slots.Count )
		{
			var slot = AddChild<Sandbox.UI.Panel>( "editor-item" );
			_slots.Add( slot );
			_caps.Add( slot.AddChild( new Sandbox.UI.Label( "", "superuser-kbd" ) ) );
			_labels.Add( SuperuserText.Clip( slot.AddChild( new Sandbox.UI.Label( "", "editor-label" ) ) ) );
		}
		var item = _slots[_used];
		var label = _labels[_used];
		var shortcut = _caps[_used];
		_used++;
		item.SetClass( "hidden", false );
		item.SetClass( "rule", kind == "divider" );
		item.SetClass( "swatch", kind == "swatch" );
		item.SetClass( "primary", tone == "primary" );
		item.SetClass( "muted", tone == "muted" );
		item.SetClass( "mono", tone == "mono" );
		item.SetClass( "active", tone == "active" );
		item.SetClass( "disabled", tone == "disabled" );
		if ( kind == "swatch" ) item.Style.BackgroundColor = tint;
		else item.Style.BackgroundColor = null;
		shortcut.SetClass( "hidden", key == "" );
		label.SetClass( "hidden", text == "" );
		if ( shortcut.Text != key ) shortcut.Text = key;
		// Translate action hints, never the area's name or the script's own status.
		if ( kind == "key" ) text = SuperuserLocale.Text( text );
		if ( label.Text != text ) label.Text = SBChatText.Clean( text, 96 );
	}

	public void End()
	{
		for ( int i = _used; i < _slots.Count; i++ ) _slots[i].SetClass( "hidden", true );
		SetClass( "hidden", _used == 0 );
	}
}
