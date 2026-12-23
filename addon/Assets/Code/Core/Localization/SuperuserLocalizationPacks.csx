/// <summary>
/// Registers all 7 bundled non-English translation packs with <see cref="SuperuserLocale"/> as lazy loaders. Only the
/// currently active language pack is ever populated, keeping startup and English-mode overhead near zero.
/// </summary>
public static class SuperuserLocalizationPacks
{
	/// <summary>
	/// Whenever the menu starts and after a script reload: Breen retains the registry across plays, but its delegates
	/// belong to one script generation.
	/// </summary>
	public static void BindLoaders()
	{
		System.Action<Dictionary<string, string>> ru = d => { SuperuserLocaleRu.Fill( d ); };
		System.Action<Dictionary<string, string>> ptBr = d => { SuperuserLocalePtBr.Fill( d ); };
		System.Action<Dictionary<string, string>> zhCn = d => { SuperuserLocaleZhCn.Fill( d ); };
		System.Action<Dictionary<string, string>> de = d => { SuperuserLocaleDe.Fill( d ); };
		System.Action<Dictionary<string, string>> fr = d => { SuperuserLocaleFr.Fill( d ); };
		System.Action<Dictionary<string, string>> ja = d => { SuperuserLocaleJa.Fill( d ); };
		System.Action<Dictionary<string, string>> ko = d => { SuperuserLocaleKo.Fill( d ); };
		SuperuserLocale.Register( "ru", ru );
		SuperuserLocale.Register( "pt-br", ptBr );
		SuperuserLocale.Register( "zh-cn", zhCn );
		SuperuserLocale.Register( "de", de );
		SuperuserLocale.Register( "fr", fr );
		SuperuserLocale.Register( "ja", ja );
		SuperuserLocale.Register( "ko", ko );
	}
}
