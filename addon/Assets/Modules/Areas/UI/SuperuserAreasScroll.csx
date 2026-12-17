/// <summary>
/// The area window's scrolling column. Writing a text field's text (the messages, the damage stepper, even hidden)
/// moves its caret, and the engine later scrolls the field's scrolling parent to that caret on its own
/// (Label._caretIntoView): the window opened scrolled half way down. Here the offset moves only with the mouse wheel
/// or while a field in it is being typed in; any other change is put back.
/// </summary>
public sealed class SuperuserAreasScroll : Sandbox.UI.Panel
{
	const float WheelSeconds = 0.6f;
	Vector2 _kept;
	float _wheelUntil;

	/// <summary>Fields whose typing may scroll the column (their caret is theirs to show).</summary>
	public List<Sandbox.UI.Panel> Fields { get; private set; } = new List<Sandbox.UI.Panel>();

	public override void OnMouseWheel( Vector2 value )
	{
		_wheelUntil = RealTime.Now + WheelSeconds;
		base.OnMouseWheel( value );
	}

	public override void Tick()
	{
		base.Tick();
		var offset = ScrollOffset;
		if ( offset == _kept ) return;
		if ( RealTime.Now < _wheelUntil || Typing() ) _kept = offset;
		else ScrollOffset = _kept;
	}

	bool Typing()
	{
		for ( var i = 0; i < Fields.Count; i++ )
			if ( Fields[i].HasFocus ) return true;
		return false;
	}
}
