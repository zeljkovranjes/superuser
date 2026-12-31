/// <summary>Downloads leave the editor, uploads enter it. Keep that order even in script-defined toolbars.</summary>
public sealed class SBWorkbenchTransfer
{
	public SuperuserAction Export { get; private set; }
	public SuperuserAction Import { get; private set; }

	public SBWorkbenchTransfer( Sandbox.UI.Panel parent, System.Action export, System.Action import )
	{
		Export = Add( parent, true, export );
		Import = Add( parent, false, import );
	}

	public static SuperuserAction Add( Sandbox.UI.Panel parent, bool export, System.Action click, string caption = null )
	{
		var icon = export ? "download" : "upload";
		if ( parent is SBWorkbenchFooter footer )
		{
			var action = footer.Button( export ? "Export" : "Import", !export, click );
			action.LeadingIcon( icon );
			return action;
		}
		return parent.AddChild( new SuperuserIconButton( icon, caption ?? SuperuserLocale.Text( export ? "Export layout" : "Import layout" ), "", click ) );
	}
}
