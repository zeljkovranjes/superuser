/// <summary>Title row with space for trailing controls. The caller owns expansion, memory and filtering.</summary>
public static class SuperuserSectionHeader
{
	public static Sandbox.UI.Panel Add( Sandbox.UI.Panel parent, string text ) => Create( parent, text, "ui-caption" );

	static Sandbox.UI.Panel Create( Sandbox.UI.Panel parent, string text, string caption )
	{
		var header = parent.AddChild<Sandbox.UI.Panel>( "ui-heading" );
		SuperuserText.Clip( header.AddChild( new Sandbox.UI.Label( text ) ) ).AddClass( caption );
		return header;
	}

	public static Sandbox.UI.Panel Toggle( Sandbox.UI.Panel parent, string text, bool leading )
	{
		var header = Create( parent, text, leading ? "section-title" : "ui-caption" );
		var chevron = SuperuserIcons.Add( header, leading ? "chevron-right" : "chevron-down" );
		chevron.AddClass( leading ? "section-chevron" : "rail-chevron" );
		if ( leading ) header.SetChildIndex( chevron, 0 );
		return header;
	}
}
