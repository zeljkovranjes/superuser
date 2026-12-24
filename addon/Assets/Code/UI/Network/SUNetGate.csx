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
		// A control that isn't in a menu yet finds out which server that shows once it is
		var known = data is not null && data.Remote is not null;
		if ( !known && SuperuserMenuSections.Root( control ) is not null ) return;
		var gate = control.AddChild( new SUNetGate() );
		gate._command = command;
		if ( !known ) return;
		gate._remote = data.Remote;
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
		if ( RealTime.Now < _next ) return;
		if ( _remote is null )
		{
			var root = SuperuserMenuSections.Root( this );
			if ( root is null || root.Data is null ) return;
			_remote = root.Data.Remote;
			if ( _remote is null )
			{
				Delete( true );
				return;
			}
		}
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
