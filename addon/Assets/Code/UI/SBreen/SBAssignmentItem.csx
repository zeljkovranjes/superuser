/// <summary>Private editor row. A draft stays with the selected stable ID, never a list index or display name.</summary>
public sealed class SBAssignmentItem
{
	public string Scope;
	public string Key;
	public string Title;
	public string Rank;
	public string Color;
	public string Source;
	public string Inherited;
	public string Draft;
	public string Id => Scope + ":" + Key;
	public bool Preset => Scope == "preset" || Scope == "example";
	public string Saved => Source == "" ? Inherited : Source;
	public SuperuserButton Button;
	public SBStyledText Mini;

	public static SBAssignmentItem Read( JsonObject row )
	{
		var item = new SBAssignmentItem();
		item.Scope = SuperuserMenuHostRows.Text( row, "scope" );
		item.Key = SuperuserMenuHostRows.Text( row, "key" );
		item.Title = SuperuserMenuHostRows.Text( row, "title" );
		item.Rank = SuperuserMenuHostRows.Text( row, "rank" );
		item.Color = SuperuserMenuHostRows.Text( row, "color" );
		item.Source = SuperuserMenuHostRows.Text( row, "source" );
		return item;
	}

	public static Sandbox.UI.Label Caption( Sandbox.UI.Panel parent, string text, string style )
	{
		var label = SuperuserText.Clip( parent.AddChild( new Sandbox.UI.Label( "", style ) ) );
		label.IsRich = false;
		label.Tokenize = false;
		label.Text = text;
		return label;
	}

	public void Add( Sandbox.UI.Panel parent, SBAssignmentStudio studio )
	{
		var line = parent.AddChild<Sandbox.UI.Panel>( "assignment-line" );
		System.Action pick = () => studio.Pick( this );
		Button = line.AddChild( new SuperuserButton( "", "ghost studio-entry assignment-row", pick ) );
		Button.Tooltip = Preset ? SuperuserLocale.Text( "Apply preset" ) + ": " + Title : Title + " / " + Key;
		if ( Scope == "rank" ) Button.AddChild<Sandbox.UI.Panel>( "assignment-swatch" ).Style.BackgroundColor = SuperuserColours.Parse( Color );
		else SuperuserIcons.Add( Button, Preset ? "star" : "person" );
		Caption( Button, Title, "assignment-name" );
		Mini = Button.AddChild( new SBStyledText() );
		if ( !Preset ) Mini.Show( Saved, Color );
		if ( Scope != "preset" ) return;
		System.Action remove = () => studio.DeletePreset( this );
		line.AddChild( new SuperuserIconButton( "delete", SuperuserLocale.Text( "Delete preset" ), "", remove ) );
	}
}
