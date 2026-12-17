/// <summary>
/// The Storage page's building blocks: a card (icon, title, "In use" badge, one line of what it is), label/value fact
/// rows, a one-line state with an icon, and a status pill. Tones are classes ("ok", "pending", "error"), never styles.
/// </summary>
public static class SuperuserStorageParts
{
	/// <summary>A label with <paramref name="text"/> (translated) and a class.</summary>
	public static Sandbox.UI.Label Text( Sandbox.UI.Panel parent, string text, string style )
	{
		var label = parent.AddChild( new Sandbox.UI.Label( text == "" ? "" : SuperuserLocale.Text( text ) ) );
		label.AddClass( style );
		return label;
	}

	/// <summary>A card: its head (icon, title, the "In use" badge, hidden until <see cref="InUse"/>), then its body. Returns the card.</summary>
	public static Sandbox.UI.Panel Card( Sandbox.UI.Panel parent, string icon, string title )
	{
		var card = parent.AddChild<Sandbox.UI.Panel>( "storage-card" );
		var head = card.AddChild<Sandbox.UI.Panel>( "storage-card-head" );
		SuperuserIcons.Add( head, icon ).AddClass( "storage-card-icon" );
		Text( head, title, "storage-card-title" );
		var badge = head.AddChild<Sandbox.UI.Panel>( "storage-badge hidden" );
		SuperuserIcons.Add( badge, "check" ).AddClass( "storage-badge-icon" );
		Text( badge, "In use", "storage-badge-text" );
		return card;
	}

	/// <summary>Marks a card made by <see cref="Card"/> as the one in use (badge and accent border), or not.</summary>
	public static void InUse( Sandbox.UI.Panel card, bool inUse )
	{
		card.SetClass( "in-use", inUse );
		foreach ( var head in card.Children )
		{
			if ( !head.HasClass( "storage-card-head" ) ) continue;
			foreach ( var part in head.Children )
				if ( part.HasClass( "storage-badge" ) ) part.SetClass( "hidden", !inUse );
		}
	}

	/// <summary>A fact row: a label and its value. Returns the row; its value label is its last child (<see cref="Value"/>).</summary>
	public static Sandbox.UI.Panel Fact( Sandbox.UI.Panel parent, string label )
	{
		var row = parent.AddChild<Sandbox.UI.Panel>( "storage-fact" );
		Text( row, label, "storage-fact-label" );
		Text( row, "", "storage-fact-value" );
		return row;
	}

	/// <summary>Shows a fact row with <paramref name="value"/>, or hides it when the value is "".</summary>
	public static void Value( Sandbox.UI.Panel fact, string value )
	{
		fact.SetClass( "hidden", value == "" );
		foreach ( var child in fact.Children )
			if ( child is Sandbox.UI.Label label && child.HasClass( "storage-fact-value" ) ) label.Text = value;
	}

	/// <summary>A one-line state: an icon and a sentence, toned by <see cref="State"/>.</summary>
	public static Sandbox.UI.Panel Line( Sandbox.UI.Panel parent, string style )
	{
		var line = parent.AddChild<Sandbox.UI.Panel>( "storage-state" );
		line.AddClass( style );
		SuperuserIcons.Add( line, "check" ).AddClass( "storage-state-icon" );
		Text( line, "", "storage-state-text" );
		return line;
	}

	/// <summary>
	/// Shows <paramref name="text"/> on a line made by <see cref="Line"/> (or a pill made by <see cref="Pill"/>) with
	/// <paramref name="tone"/> ("ok", "pending", "error" or "" plain) and its icon; hides it when the text is "".
	/// </summary>
	public static void State( Sandbox.UI.Panel line, string text, string tone )
	{
		line.SetClass( "hidden", text == "" );
		line.SetClass( "ok", tone == "ok" );
		line.SetClass( "pending", tone == "pending" );
		line.SetClass( "error", tone == "error" );
		var icon = tone == "ok" ? "check" : tone == "pending" ? "timer" : tone == "error" ? "warning" : "help";
		foreach ( var child in line.Children )
		{
			var label = child as Sandbox.UI.Label;
			if ( label is null ) continue;
			if ( child.HasClass( "superuser-icon" ) ) SuperuserIcons.Set( label, icon );
			else label.Text = text;
		}
	}

	/// <summary>A status pill: an icon and a few words, toned like a line (<see cref="State"/>).</summary>
	public static Sandbox.UI.Panel Pill( Sandbox.UI.Panel parent )
	{
		var pill = parent.AddChild<Sandbox.UI.Panel>( "storage-pill" );
		SuperuserIcons.Add( pill, "check" ).AddClass( "storage-pill-icon" );
		Text( pill, "", "storage-pill-text" );
		return pill;
	}
}
