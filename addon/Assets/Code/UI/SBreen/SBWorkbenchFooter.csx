/// <summary>Keep the status on the left and the studio's own actions in order on the right.</summary>
public sealed class SBWorkbenchFooter : Sandbox.UI.Panel
{
	public SuperuserChip Badge { get; private set; }
	public Sandbox.UI.Label Status { get; private set; }

	public SBWorkbenchFooter()
	{
		AddClass( "ui-footer ui-action-row studio-footer" );
		Badge = SuperuserStatusBadge.Add( this, "", "" );
		Status = SuperuserText.Clip( AddChild( new Sandbox.UI.Label( "", "ui-action-status" ) ) );
		Status.IsRich = false;
		Status.Tokenize = false;
	}

	public void ShowStatus( string badge, string tone, string text )
	{
		Badge.Set( SuperuserLocale.Text( badge ), tone );
		Status.Text = text;
		Status.SetClass( "error", tone == "error" );
	}

	public SuperuserButton Button( string label, bool primary, System.Action action )
	{
		return AddChild( new SuperuserButton( SuperuserLocale.Text( label ), primary ? "primary" : "secondary", action ) );
	}
}
