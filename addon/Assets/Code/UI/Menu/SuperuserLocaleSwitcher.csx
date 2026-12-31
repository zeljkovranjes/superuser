/// <summary>Use the same keyboard, selection and focus handling as the rest of the menu.</summary>
public sealed class SuperuserLocaleSwitcher : Sandbox.UI.Panel
{
	public SuperuserLocaleSwitcher()
	{
		AddClass( "rail-language" );
		var languages = AddChild( new SuperuserDropdown() );
		languages.AddClass( "ui-compact" );
		languages.TooltipClass = "superuser-tooltip";
		languages.Tooltip = SuperuserLocale.Text( "Language" );
		var server = SuperuserLocale.NativeName( SuperuserLocale.ServerDefault() );
		languages.Add( "", SuperuserLocale.Format( "Server default ({0})", server, null, null ) );
		var codes = SuperuserLocale.Codes();
		for ( int i = 0; i < codes.Count && i < SuperuserLocale.LanguageCount; i++ )
		{
			var code = codes[i];
			languages.AddWithHint( code, SuperuserLocale.NativeName( code ), code.ToUpperInvariant() );
		}
		languages.Set( SuperuserLocale.OverrideCode(), false );
		languages.PreferAbove = true;
		languages.Badge( "globe", SuperuserLocale.ShortCode( SuperuserLocale.Code() ) );
		System.Action<string> select = code => { SuperuserLocaleMemory.Set( code ); };
		languages.Changed = select;
	}
}
