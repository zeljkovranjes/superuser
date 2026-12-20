public static class SBDocumentSettingTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		var prefix = "    indented\r\n\r\n";
		var body = prefix + new string( 'a', SuperuserSettingDefinition.MaximumDocumentLength - prefix.Length );
		var document = new SuperuserSettingDefinition( "example", "example.body", "text", body, 0, 0, "", "", "", "Page", "", false, "", "", true );
		var plain = new SuperuserSettingDefinition( "example", "example.title", "text", "", 0, 0, "", "", "", "Title", "", false );
		if ( document.Refusal( body + "x" ) is null || document.Refusal( "ok\0bad" ) is null || document.Refusal( "one\ntwo" ) is not null
			|| plain.Refusal( "one\ntwo" ) is null || plain.Refusal( new string( 'a', SuperuserSettingDefinition.MaximumTextLength + 1 ) ) is null )
			failures.Add( "Only document settings should accept long, multi-line text within the document limit." );
		var files = new SuperuserSettingsFiles();
		var registry = new SuperuserSettingRegistry();
		registry.Declare( document, files );
		if ( registry.Value( document.Key ) != body.Replace( "\r\n", "\n" ) ) failures.Add( "Document defaults lost Markdown indentation or blank lines." );
		var saved = files.Module( document.Module );
		saved.Set( document.Key, "", "# Welcome\r\n\r\n    code\r\n" );
		registry.Refresh( files, document.Key );
		if ( registry.Value( document.Key ) != "# Welcome\n\n    code\n" ) failures.Add( "Stored documents lost Markdown formatting." );
		return failures;
	}
}
