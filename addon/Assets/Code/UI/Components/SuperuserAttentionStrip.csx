/// <summary>One actionable alert. Hide completely when there is nothing to report.</summary>
public sealed class SuperuserAttentionStrip : Sandbox.UI.Panel
{
	Sandbox.UI.Label _message;
	SuperuserButton _open;

	public SuperuserAttentionStrip( System.Action open )
	{
		AddClass( "attention-strip hidden" );
		_message = SuperuserText.Clip( AddChild( new Sandbox.UI.Label( "" ) ) );
		_message.AddClass( "attention-message" );
		_open = AddChild( new SuperuserButton( "", "ghost", open ) );
		SuperuserIcons.Add( _open, "chevron-right" );
	}

	public void Present( string message, string detail, string action, bool danger )
	{
		SetClass( "hidden", string.IsNullOrEmpty( message ) );
		SetClass( "danger", danger );
		_message.Text = message;
		_message.Tooltip = detail;
		_open.Text = action;
	}
}
