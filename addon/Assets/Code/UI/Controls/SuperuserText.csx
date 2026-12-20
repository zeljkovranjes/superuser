/// <summary>
/// Keep long labels within their boxes and highlight plain-text search matches.
/// </summary>
public static class SuperuserText
{
	// Paint a range in the original label. Never interpret untrusted player names as rich text.
	public static void MatchName( Sandbox.UI.Label label, string word )
	{
		var typed = (word ?? "").Trim();
		var at = SuperuserSteamIdText.MatchAt( label.Text, typed );
		label.ShouldDrawSelection = at >= 0;
		if ( at < 0 )
		{
			label.SetSelection( 0, 0 );
			return;
		}
		label.SelectionColor = SuperuserUiSystem.Current().Aurora.Accent.WithAlpha( 0.32f );
		label.SetSelection( at, at + typed.Length );
	}

	/// <summary>One line, cut with an ellipsis where its box ends.</summary>
	public static Sandbox.UI.Label Clip( Sandbox.UI.Label label )
	{
		label.AddClass( "superuser-clip" );
		return label;
	}

	/// <summary>
	/// Wraps up to <paramref name="lines"/> lines of <paramref name="lineHeight"/> pixels, then an ellipsis.
	/// </summary>
	public static Sandbox.UI.Label Clamp( Sandbox.UI.Label label, int lines, float lineHeight )
	{
		label.AddClass( "superuser-clamp" );
		label.Style.LineHeight = Sandbox.UI.Length.Pixels( lineHeight );
		label.Style.MaxHeight = Sandbox.UI.Length.Pixels( lineHeight * lines );
		return label;
	}

	/// <summary>A vertical hairline between inline items in a row.</summary>
	public static Sandbox.UI.Panel Separator( Sandbox.UI.Panel parent )
	{
		return parent.AddChild<Sandbox.UI.Panel>( "superuser-sep" );
	}
}
