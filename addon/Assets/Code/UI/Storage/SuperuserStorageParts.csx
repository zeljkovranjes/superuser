/// <summary>Storage's field labels, settings rows and keyboard-accessible backend previews.</summary>
public static class SuperuserStorageParts
{
	public static Sandbox.UI.Label Text( Sandbox.UI.Panel parent, string text, string style )
	{
		var label = parent.AddChild( new Sandbox.UI.Label( text == "" ? "" : SuperuserLocale.Text( text ) ) );
		label.AddClass( style );
		return label;
	}

	public static SuperuserButton Button( Sandbox.UI.Panel parent, string label, string kind, System.Action action )
	{
		return parent.AddChild( new SuperuserButton( SuperuserLocale.Text( label ), kind, action ) );
	}

	public static SuperuserButton Choice( Sandbox.UI.Panel parent, string icon, string title, string about, System.Action select )
	{
		var card = Button( parent, "", "storage-choice ui-card", select );
		var head = card.AddChild<Sandbox.UI.Panel>( "storage-choice-head" );
		SuperuserIcons.Add( head, icon );
		Text( head, title, "storage-name" );
		SuperuserIcons.Add( head, "check" ).AddClass( "storage-check" );
		Text( card, about, "storage-hint" );
		return card;
	}

	public static Sandbox.UI.Panel Row( Sandbox.UI.Panel parent, string title, string description )
	{
		var row = parent.AddChild<Sandbox.UI.Panel>( "superuser-row" );
		var words = row.AddChild<Sandbox.UI.Panel>( "row-label" );
		Text( words, title, "row-name" );
		if ( description != "" ) Text( words, description, "storage-hint" );
		return row;
	}

	public static void Result( SuperuserStatusMark mark, string text, string tone )
	{
		mark.Text = text ?? "";
		mark.Loading( tone == "pending" );
		mark.SetClass( "hidden", tone != "pending" && mark.Text == "" );
		mark.SetClass( "ok", tone == "ok" );
		mark.SetClass( "error", tone == "error" );
	}

	public static void Message( Sandbox.UI.Label label, string text, string tone )
	{
		label.Text = text ?? "";
		label.SetClass( "hidden", label.Text == "" );
		label.SetClass( "ok", tone == "ok" );
		label.SetClass( "pending", tone == "pending" );
		label.SetClass( "error", tone == "error" );
	}
}
