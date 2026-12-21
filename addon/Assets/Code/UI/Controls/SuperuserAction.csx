/// <summary>One activation path for buttons, icon actions and segmented choices. Groups own their own keyboard focus.</summary>
public class SuperuserAction : Sandbox.UI.Panel
{
	public System.Action PressAction { get; private set; }

	public void BindAction( System.Action action )
	{
		PressAction = action;
		AcceptsFocus = !HasClass( "cell" );
		TooltipClass = "superuser-tooltip";
		AddClass( "superuser-action" );
	}

	public void SetEnabled( bool enabled, string reason )
	{
		AcceptsFocus = enabled && !HasClass( "cell" );
		SetClass( "disabled", !enabled );
		ShowTip( enabled ? "" : reason ?? "" );
	}

	protected virtual void ShowTip( string reason ) => Tooltip = reason;

	public void Press()
	{
		if ( !HasClass( "disabled" ) && PressAction is not null ) PressAction();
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
