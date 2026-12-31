/// <summary>A keyboard-accessible module badge. Keep the state legible even when a long name needs clipping.</summary>
public sealed class SuperuserModuleLink
{
	SuperuserChip _badge;
	Sandbox.UI.Label _name;
	SuperuserMenuSlot _destination;
	string _id;
	string _state;
	string _problem;

	public SuperuserButton Button { get; private set; }

	public SuperuserModuleLink( Sandbox.UI.Panel parent )
	{
		System.Action open = Open;
		Button = parent.AddChild( new SuperuserButton( "", "ghost", open ) );
		Button.AddClass( "module-link" );
		_badge = SuperuserStatusBadge.Add( Button, "", "" );
		_name = SuperuserText.Clip( _badge.AddChild( new Sandbox.UI.Label( "", "module-link-name" ) ) );
		_badge.SetChildIndex( _name, 0 );
	}

	public void Show( SuperuserMenuModule module, SuperuserMenuSlot destination )
	{
		_id = module.Id;
		_destination = destination;
		var name = module.Title != "" ? module.Title : module.Id;
		var state = SuperuserModulesRules.State( module );
		if ( _state == state && _problem == module.Problem && _name.Text == name ) return;
		_state = state;
		_problem = module.Problem;
		_name.Text = name;
		var tone = state == "off" ? "warn" : SuperuserModulesRules.Tone( module );
		var words = SuperuserModulesRules.StateWords( module );
		_badge.Set( state == "failed" ? SuperuserLocale.Text( "Failed" ) : words, tone );
		Button.Tooltip = state == "failed" ? words : "";
	}

	void Open()
	{
		var root = SuperuserMenuSections.Root( Button );
		if ( root is null || !_destination.Allowed || _destination.Broken ) return;
		if ( !SuperuserMenuDiscovery.Allowed( _destination, root.Data ) ) return;
		var module = SuperuserModulesRules.Find( root.Data, _id );
		if ( module is null ) return;
		if ( _destination.Id == "modules" ) root.Go( "modules", _id );
		else if ( module.Running && _destination.Section.Module() == _id ) root.Go( _destination.Id, "" );
	}
}
