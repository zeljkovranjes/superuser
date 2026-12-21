/// <summary>
/// A compact outcome pill. Pending and warnings are amber, success is green and errors are red.
/// The empty state leaves a plain label.
/// </summary>
public sealed class SuperuserChip : Sandbox.UI.Panel
{
	SuperuserStatusMark _text;
	string _state = "";

	public SuperuserChip( string text, string state )
	{
		AddClass( "superuser-chip" );
		_text = AddChild( new SuperuserStatusMark( "" ) );
		_text.AddClass( "badge-caption" );
		Set( text, state );
	}

	/// <summary>Shows <paramref name="text"/> in <paramref name="state"/> ("", "pending", "ok", "warn", "error"); nothing changes when both are the same.</summary>
	public void Set( string text, string state )
	{
		text = text ?? "";
		state = state ?? "";
		if ( text == _text.Text && state == _state ) return;
		var wasPending = _state == "pending";
		_text.Text = text;
		_text.Loading( state == "pending" );
		if ( _state != "" ) RemoveClass( _state );
		_state = state;
		if ( state != "" ) AddClass( state );
		// A pending chip turning into its result fades its new words in once
		SetClass( "result", wasPending && state != "pending" );
	}
}
