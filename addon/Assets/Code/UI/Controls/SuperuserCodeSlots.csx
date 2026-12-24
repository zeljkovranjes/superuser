/// <summary>One real entry for editing, selection and paste. Slots never request focus on mount.</summary>
public sealed class SuperuserCodeSlots : Sandbox.UI.Panel
{
	Sandbox.UI.Label[] _slots;
	SuperuserTextField _field;
	bool _mask;
	int _cursor = -1;
	public string Value { get; private set; } = "";
	public System.Action<string> Changed { get; set; }

	public void Build( string initial, int length, bool mask, bool disabled )
	{
		AddClass( "code-slots" );
		_mask = mask;
		_slots = new Sandbox.UI.Label[length];
		for ( int i = 0; i < length; i++ )
		{
			var cell = AddChild<Sandbox.UI.Panel>( "code-cell" );
			_slots[i] = cell.AddChild( new Sandbox.UI.Label( "", "code-digit" ) );
		}
		_field = SuperuserSearchInput.Plain( this, "", "", 128 );
		_field.AddClass( "code-entry" );
		_field.ReadOnly = disabled;
		_field.AcceptsFocus = !disabled;
		_field.Text = initial;
		UpdateValue();
	}

	void UpdateValue()
	{
		var raw = _field.Text ?? "";
		var digits = "";
		var next = 0;
		for ( int i = 0; i < raw.Length && digits.Length < _slots.Length; i++ )
		{
			if ( raw[i] < '0' || raw[i] > '9' ) continue;
			digits += raw[i];
			if ( i < _field.CaretPosition ) next++;
		}
		if ( raw != digits )
		{
			_field.Text = digits;
			_field.CaretPosition = next;
		}
		if ( digits == Value ) return;
		Value = digits;
		for ( int i = 0; i < _slots.Length; i++ )
		{
			_slots[i].Text = i >= digits.Length ? "" : _mask ? "*" : digits.Substring( i, 1 );
			_slots[i].Parent.SetClass( "filled", i < digits.Length );
		}
		SetClass( "complete", digits.Length == _slots.Length );
		var changed = Changed;
		if ( changed is not null ) changed( digits );
	}

	protected override void OnMouseDown( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseDown( e );
		if ( e.MouseButton != MouseButtons.Left || _field.ReadOnly ) return;
		e.StopPropagation();
		_field.Focus();
		var at = 0;
		while ( at < Value.Length && MousePosition.x > _slots[at].Parent.Box.Rect.Center.x - Box.Rect.Left ) at++;
		_field.CaretPosition = at;
	}

	public override void Tick()
	{
		base.Tick();
		if ( Value != _field.Text ) UpdateValue();
		var cursor = _field.HasFocus ? Math.Min( _field.CaretPosition, _slots.Length - 1 ) : -1;
		if ( _cursor == cursor ) return;
		if ( _cursor >= 0 ) _slots[_cursor].Parent.RemoveClass( "cursor" );
		_cursor = cursor;
		if ( cursor >= 0 ) _slots[cursor].Parent.AddClass( "cursor" );
	}
}
