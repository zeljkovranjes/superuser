/// <summary>
/// Lies over a control that changes something, while the menu shows another server. When the command can't be used there it
/// dims the control, takes its presses and says why in its tooltip. Nothing is added while the menu shows its own server.
/// </summary>
public sealed class SUNetGate : Sandbox.UI.Panel
{
	SUNetContext _remote;
	string _command;
	string _why = "";
	float _next;

	public static void Over( Sandbox.UI.Panel control, SuperuserMenuData data, string command )
	{
		if ( data is null || data.Remote is null ) return;
		var gate = control.AddChild( new SUNetGate() );
		gate._remote = data.Remote;
		gate._command = command;
		gate.Refresh();
	}

	public SUNetGate()
	{
		AddClass( "net-gate" );
		TooltipClass = "superuser-tooltip";
	}

	public override void Tick()
	{
		base.Tick();
		if ( _remote is null || RealTime.Now < _next ) return;
		Refresh();
	}

	void Refresh()
	{
		_next = RealTime.Now + 0.5f;
		var why = _remote.Why( _command );
		if ( why == _why ) return;
		_why = why;
		Tooltip = SuperuserLocale.Text( why );
		SetClass( "closed", why != "" );
		Parent.SetClass( "net-gated", why != "" );
	}

	protected override void OnMouseDown( Sandbox.UI.MousePanelEvent e )
	{
		e.StopPropagation();
	}

	protected override void OnClick( Sandbox.UI.MousePanelEvent e )
	{
		e.StopPropagation();
	}
}
