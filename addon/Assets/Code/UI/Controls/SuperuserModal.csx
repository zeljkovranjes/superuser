/// <summary>
/// A SuperuserModalShell hosted on a focus-restoring menu layer. Set Layer.ScrimCloses to false for protected drafts.
/// </summary>
public sealed class SuperuserModal : SuperuserModalShell
{
	/// <summary>The layer (and scrim) it lives in.</summary>
	public SuperuserLayer Layer { get; private set; }

	/// <summary>Open a sm, md or lg dialog, or a workspace (m, l, sheet).</summary>
	public static SuperuserModal Open( Sandbox.UI.Panel anyPanel, string size, string title, string subtitle )
	{
		var layer = SuperuserLayer.Open( anyPanel, true );
		layer.AddClass( "modal-layer" );
		layer.RememberFocus();
		var modal = layer.AddChild( new SuperuserModal( size, title, subtitle ) );
		modal.Layer = layer;
		// A neutral keyboard target, never the destructive action or a field behind the scrim.
		modal.AcceptsFocus = true;
		modal.Focus();
		return modal;
	}

	public SuperuserModal( string size, string title, string subtitle )
	{
		System.Action close = Close;
		BuildShell( size, title, subtitle, close );
	}

	public void Close()
	{
		if ( Layer is not null && Layer.IsValid() ) Layer.Close();
	}

	/// <summary>Asks a yes/no question that can't be undone: Cancel, and a red confirm button.</summary>
	public static SuperuserModal Confirm( Sandbox.UI.Panel anyPanel, string title, string text, string confirmLabel, System.Action confirmed )
	{
		var modal = Open( anyPanel, "sm", title, "" );
		modal.AddClass( "confirm" );
		modal.Body.AddChild( new Sandbox.UI.Label( text ) ).AddClass( "modal-text" );
		System.Action cancel = modal.Close;
		modal.AddAction( SuperuserLocale.Text( "Cancel" ), "secondary", cancel );
		System.Action yes = () =>
		{
			modal.Close();
			confirmed();
		};
		modal.AddAction( confirmLabel, "destructive danger", yes );
		return modal;
	}
}
