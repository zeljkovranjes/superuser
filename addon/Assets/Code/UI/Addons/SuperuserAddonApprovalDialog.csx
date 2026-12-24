/// <summary>What an owner reads before an external addon is turned on: where it comes from, that it isn't sandboxed, and what it asks for.</summary>
public static class SuperuserAddonApprovalDialog
{
	public static void Open( Sandbox.UI.Panel anyPanel, SuperuserMenuModule module, System.Action approved )
	{
		var title = module.Title != "" ? module.Title : module.Id;
		var modal = SuperuserModal.Open( anyPanel, "md", SuperuserLocale.Format( "Turn on {0}?", title ), "" );
		modal.AddClass( "confirm" );
		var source = modal.Body.AddChild<Sandbox.UI.Panel>( "external-source" );
		SuperuserAddonMark.Icon( source, module.Workshop );
		SuperuserText.Clip( source.AddChild( new Sandbox.UI.Label( SuperuserAddonMark.Package( module.Workshop ), "external-package" ) ) );
		if ( module.Workshop != "" )
		{
			System.Action page = () => SuperuserAddonMark.OpenPage( module.Workshop );
			source.AddChild( new SuperuserButton( SuperuserLocale.Text( "Workshop page" ), "ghost", page ) );
		}
		if ( module.Notice != "" ) Text( modal, module.Notice ).AddClass( "external-notice" );
		Text( modal, SuperuserLocale.Text( "This is full code, not a sandboxed module. It can do anything on this server, and it already runs while the addon is mounted. Turn it on only if you trust its author." ) );
		var powers = SuperuserAddonRules.Powers( module.Id, module.Declared );
		if ( powers.Count > 0 )
		{
			SuperuserSectionHeader.Add( modal.Body, SuperuserLocale.Text( "Through Superuser" ) );
			foreach ( var power in powers ) Text( modal, "• " + SuperuserLocale.Text( power ) );
		}
		var own = new List<string>();
		foreach ( var key in SuperuserAddonRules.List( module.Declared ) ) if ( key.StartsWith( module.Id + "." ) ) own.Add( key );
		if ( own.Count > 0 )
		{
			SuperuserSectionHeader.Add( modal.Body, SuperuserLocale.Text( "Permissions it adds" ) );
			Text( modal, string.Join( ", ", own ) );
		}
		if ( module.Declared == "" ) Text( modal, SuperuserLocale.Text( SuperuserAddonMark.Undeclared ) );
		System.Action cancel = modal.Close;
		modal.AddAction( SuperuserLocale.Text( "Cancel" ), "secondary", cancel );
		System.Action yes = () =>
		{
			modal.Close();
			approved();
		};
		modal.AddAction( SuperuserLocale.Text( "Turn on" ), "primary", yes );
	}

	static Sandbox.UI.Label Text( SuperuserModal modal, string text )
	{
		var label = modal.Body.AddChild( new Sandbox.UI.Label( text, "modal-text" ) );
		label.Tokenize = false;
		return label;
	}
}
