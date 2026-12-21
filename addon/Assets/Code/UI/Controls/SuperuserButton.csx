/// <summary>
/// Shared text button and segmented tab. Text kinds (the class
/// it takes): "primary" (light fill, dark text; one per view, bottom right), "secondary" (a quiet tone), "ghost" (text
/// only; a tone shows under the mouse), "destructive" (red text; "danger" fills it red, in a confirm dialog only).
/// Press with the pointer, Space or Enter. A disabled button keeps its explanatory tooltip but takes no focus.
/// </summary>
public sealed class SuperuserButton : SuperuserAction
{
	public Sandbox.UI.Label Caption { get; private set; }

	public SuperuserButton( string label, string kind, System.Action action )
	{
		if ( kind != "cell" ) AddClass( "superuser-button" );
		AddClass( kind );
		BindAction( action );
		if ( kind == "cell" && label == "" ) return;
		Caption = AddChild( new Sandbox.UI.Label( label, "button-label" ) );
		if ( kind == "cell" ) SuperuserText.Clip( Caption ).AddClass( "cell-label" );
	}

	/// <summary>Checkable action; the caller owns the value and can reject a change.</summary>
	public static SuperuserButton Checkbox( Sandbox.UI.Panel parent, string label, bool selected, System.Action toggle )
	{
		var button = parent.AddChild( new SuperuserButton( label, "ghost ui-checkbox", toggle ) );
		button.SetClass( "checked", selected );
		var box = button.AddChild<Sandbox.UI.Panel>( "ui-check-box" );
		SuperuserIcons.Add( box, "check" );
		button.SetChildIndex( box, 0 );
		return button;
	}

	public Sandbox.UI.Label LeadingIcon( string icon )
	{
		var glyph = SuperuserIcons.Add( this, icon );
		SetChildIndex( glyph, 0 );
		return glyph;
	}

	public string Text
	{
		get => Caption.Text;
		set => Caption.Text = value;
	}
}
