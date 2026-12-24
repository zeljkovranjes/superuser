/// <summary>Use the same loading mark while waiting and after a list settles. An optional action sits below it.</summary>
public static class SuperuserEmptyState
{
	public static SuperuserStatusMark Add( Sandbox.UI.Panel parent, string message )
	{
		var mark = parent.AddChild( new SuperuserStatusMark( message ) );
		mark.AddClass( "ui-empty" );
		return mark;
	}

	public static SuperuserButton Action( Sandbox.UI.Panel parent, string label, System.Action click )
	{
		var button = parent.AddChild( new SuperuserButton( label, "secondary", click ) );
		button.AddClass( "ui-empty-action" );
		return button;
	}
}
