/// <summary>Makes an external addon's panel by the class name the host sent. Only a class derived from SuperuserPanel can be made.</summary>
public static class SuperuserAddonMount
{
	/// <summary>Adds the panel to <paramref name="parent"/>; a plain message when this machine doesn't have the class, or it fails.</summary>
	public static SuperuserPanel Add( Sandbox.UI.Panel parent, string addon, string type, string steamId )
	{
		SuperuserPanel panel = null;
		try
		{
			panel = TypeLibrary.Create<SuperuserPanel>( type );
			if ( panel is null ) throw new Exception( "There is no such panel on this machine." );
		}
		catch ( Exception e )
		{
			Log.Warning( $"Superuser: the panel {type} of the addon {addon} can't be shown: {e.Message}" );
			EmptyState.Add( parent, SuperuserLocale.Text( "This part of the addon failed. The console says why." ) );
			return null;
		}
		panel.AddClass( "sb-stack" );
		parent.AddChild( panel );
		panel.Mount( addon, steamId );
		return panel;
	}

	/// <summary>A click handler of the addon whose error closes its panel, not the menu.</summary>
	public static System.Action Guard( SuperuserPanel panel, System.Action clicked )
	{
		if ( clicked is null ) return null;
		System.Action guarded = () =>
		{
			try { clicked(); }
			catch ( Exception e ) { panel.Fail( e.Message ); }
		};
		return guarded;
	}
}
