/// <summary>Local boolean input. Counts are relative to the value originally supplied by the module.</summary>
public sealed class SuperuserReaction : Sandbox.UI.Panel
{
	SuperuserButton _button;
	Sandbox.UI.Label _glyph, _count;
	string _shape, _off, _on;
	int _base;
	public bool Value { get; private set; }
	public System.Action<bool> Changed { get; set; }

	public void Build( string shape, bool value, string off, string on, int count, bool disabled )
	{
		AddClass( "reaction" );
		_shape = shape;
		_off = off;
		_on = on;
		Value = value;
		_base = Math.Max( 0, count - (value ? 1 : 0) );
		System.Action press = Flip;
		_button = AddChild( new SuperuserButton( "", "reaction-button", press ) );
		_button.SetEnabled( !disabled, "" );
		_button.AddClass( shape );
		_glyph = SuperuserIcons.Add( _button, shape );
		_button.SetChildIndex( _glyph, 0 );
		if ( shape == "bell" && count > 0 ) _count = _button.AddChild( new Sandbox.UI.Label( count.ToString(), "reaction-total" ) );
		Paint();
	}

	void Flip()
	{
		Value = !Value;
		Paint();
		if ( _shape == "bell" ) _button.SetClass( "ring", Value && !SuperuserMotion.Calm( this ) );
		else SuperuserMotion.Pulse( _button, Value );
		var changed = Changed;
		if ( changed is not null ) changed( Value );
	}

	void Paint()
	{
		_button.SetClass( "selected", Value );
		if ( _shape == "bell" )
		{
			_button.Text = Value ? _on : _off;
			if ( _count is not null ) _count.SetClass( "hidden", Value );
			return;
		}
		_button.Text = (_base + (Value ? 1 : 0)).ToString();
		SuperuserIcons.Set( _glyph, Value ? _shape + "-filled" : _shape );
	}
}
