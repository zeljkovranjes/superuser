/// <summary>
/// The 7 bundled non-English translation packs. <see cref="SuperuserLocale"/> asks for the active language alone, on its
/// first text. Called by name and never through a kept callback: those stop working when the game reloads its scripts,
/// which it also does while it starts.
/// </summary>
public static class SuperuserLocalizationPacks
{
	/// <summary>A new table with the pack of a canonical code, or null when there is none (English).</summary>
	public static Dictionary<string, string> Filled( string code )
	{
		var table = new Dictionary<string, string>();
		switch ( code )
		{
			case "ru": SuperuserLocaleRu.Fill( table ); return table;
			case "pt-br": SuperuserLocalePtBr.Fill( table ); return table;
			case "zh-cn": SuperuserLocaleZhCn.Fill( table ); return table;
			case "de": SuperuserLocaleDe.Fill( table ); return table;
			case "fr": SuperuserLocaleFr.Fill( table ); return table;
			case "ja": SuperuserLocaleJa.Fill( table ); return table;
			case "ko": SuperuserLocaleKo.Fill( table ); return table;
		}
		return null;
	}
}
