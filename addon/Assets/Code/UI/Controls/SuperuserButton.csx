/// <summary>
/// A text button in sentence case. Kinds (the class
/// it takes): "primary" (light fill, dark text; one per view, bottom right), "secondary" (a quiet tone), "ghost" (text
/// only; a tone shows under the mouse), "destructive" (red text; "danger" fills it red, in a confirm dialog only).
/// Press with the pointer, Space or Enter. A disabled button keeps its explanatory tooltip but takes no focus.
/// </summary>
public sealed class SuperuserButton : Sandbox.UI.Panel
{
	Sandbox.UI.Label _label;
	System.Action _action;
	bool _enabled = true;

	public SuperuserButton( string label, string kind, System.Action action )
	{
		_action = action;
		AcceptsFocus = true;
		AddClass( "superuser-button" );
		AddClass( kind );
		_label = AddChild( new Sandbox.UI.Label( label ) );
		_label.AddClass( "button-label" );
		TooltipClass = "superuser-tooltip";
	}

	public string Text
	{
		get => _label.Text;
		set => _label.Text = value;
	}

	/// <summary>Enables it, or disables it with the reason as its tooltip.</summary>
	public void SetEnabled( bool enabled, string reason )
	{
		_enabled = enabled;
		AcceptsFocus = enabled;
		SetClass( "disabled", !enabled );
		Tooltip = enabled ? "" : reason ?? "";
	}

	/// <summary>Does what a click does, when enabled (probes).</summary>
	public void Press()
	{
		if ( _enabled && _action is not null ) _action();
	}

	protected override void OnClick( Sandbox.UI.MousePanelEvent e )
	{
		base.OnClick( e );
		e.StopPropagation();
		Press();
	}

	public override void OnButtonTyped( Sandbox.UI.ButtonEvent e )
	{
		var key = e.Button.ToLowerInvariant();
		if ( key == "space" || key == "enter" || key == "pad_enter" )
		{
			e.StopPropagation = true;
			Press();
			return;
		}
		base.OnButtonTyped( e );
	}
}
