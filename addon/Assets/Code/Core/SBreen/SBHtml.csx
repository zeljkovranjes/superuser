public static class SBHtml
{
	public static SBValue Call( string name, List<SBValue> args )
	{
		var source = args[0].Text;
		if ( source.Length > SBVm.MaximumText ) throw new Exception( "HTML exceeds 4096 characters." );
		if ( name == "html.escape" || name == "html.from_text" ) return SBDataValue.Text( SBHtmlEntities.Escape( source, name == "html.from_text" ) );
		if ( name == "html.unescape" ) return SBDataValue.Text( SBHtmlEntities.Decode( source ) );
		var doc = SBHtmlDocument.Read( source, name == "html.meta" ? args[1].Text : "" );
		if ( doc.Error != "" ) throw new Exception( doc.Error );
		switch ( name )
		{
			case "html.text": return SBDataValue.Text( Text( doc, -1, -1 ) );
			case "html.title": return SBDataValue.Text( doc.Title );
			case "html.meta": return SBDataValue.Text( doc.Meta );
			case "html.heading_count": return SBDataValue.Int( doc.Headings );
			case "html.heading_at":
			case "html.heading_level":
				var heading = SuperuserArgumentParser.ReadInteger( args[1].Text );
				var index = 0;
				for ( var i = 0; i < doc.Runs.Count; i++ )
				{
					var level = doc.Runs[i].Heading;
					if ( level == 0 || index++ != heading ) continue;
					return name == "html.heading_level" ? SBDataValue.Int( level ) : SBDataValue.Text( Text( doc, i, -1 ) );
				}
				return name == "html.heading_level" ? SBDataValue.Int( 0 ) : SBDataValue.Text( "" );
			case "html.link_count": return SBDataValue.Int( doc.Links.Count );
			case "html.link_text":
			case "html.link_url":
				var link = SuperuserArgumentParser.ReadInteger( args[1].Text );
				if ( link < 0 || link >= doc.Links.Count ) return SBDataValue.Text( "" );
				return SBDataValue.Text( name == "html.link_url" ? doc.Links[(int)link] : Text( doc, -1, (int)link ) );
		}
		throw new Exception( "Unknown HTML operation." );
	}

	// Every line break replaces a source tag; decoding and whitespace folding never expand the source.
	static string Text( SBHtmlDocument doc, int heading, int link )
	{
		var output = new StringBuilder();
		for ( var i = Math.Max( 0, heading ); i < doc.Runs.Count; i++ )
		{
			var run = doc.Runs[i];
			if ( heading >= 0 && i != heading && run.Block != "" ) break;
			if ( run.Block == "hr" || link >= 0 && run.Link != link ) continue;
			if ( run.Block != "" && output.Length > 0 ) output.Append( '\n' );
			output.Append( run.Text );
		}
		return output.ToString().Trim();
	}
}
