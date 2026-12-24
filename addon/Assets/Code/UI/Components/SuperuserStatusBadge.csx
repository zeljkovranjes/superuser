/// <summary>Compact status text. Use the chip's Set method to update its text and tone together.</summary>
public static class SuperuserStatusBadge
{
	public static SuperuserChip Add( Sandbox.UI.Panel parent, string text, string tone )
	{
		var chip = parent.AddChild( new SuperuserChip( text, tone ) );
		chip.AddClass( "status-badge" );
		return chip;
	}

	// The table already binds text, tone and tooltip on its pooled labels. Keep that path instead of nesting a chip.
	public static Sandbox.UI.Label AddCell( Sandbox.UI.Panel parent )
	{
		var label = SuperuserText.Clip( parent.AddChild( new Sandbox.UI.Label( "" ) ) );
		label.AddClass( "outcome-pill status-badge" );
		return label;
	}
}
