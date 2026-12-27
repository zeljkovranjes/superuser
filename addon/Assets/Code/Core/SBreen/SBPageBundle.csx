public sealed class SBPageBundle
{
	public const int MaximumTabs = 5;
	public const int MaximumImages = 4;
	public List<string> Images = new List<string>();
	public const int MaximumContent = 8192;
	public const int MaximumPacket = 78000;
	public string Title;
	public int Delay;
	public SBReaderStyle Style;
	public string DismissKey = "";
	public bool Automatic;
	string _domains;
	public List<string> Tabs = new List<string>();
	public List<string> Urls = new List<string>();
	public List<string> Formats = new List<string>();
	public List<string> Contents = new List<string>();

	/// <summary>Per tab, the site its button opens in the player's browser; "" for no button.</summary>
	public List<string> Websites = new List<string>();
	int _size;

	public static bool Allowed( string url, string domains )
	{
		return SBTrustedList.TrustedHost( SBWebPolicy.DocumentHost( url ), domains );
	}

	public void Start( string title, long delay, string domains )
	{
		Title = SBChatText.Clean( title, 64 ).Trim();
		if ( Title == "" ) Title = "Server information";
		Delay = (int)Math.Clamp( delay, 0L, 5L );
		_domains = domains;
	}

	public void Tab( string label )
	{
		if ( Tabs.Count >= MaximumTabs || Tabs.Count != Contents.Count ) throw new Exception( "Add one document per tab, up to five tabs." );
		label = SBChatText.Clean( label, 28 ).Trim();
		Tabs.Add( label == "" ? "Page " + (Tabs.Count + 1) : label );
	}

	public void Add( string url, string text, string format )
	{
		Append( url is null ? "" : Allowed( url, _domains ) ? url : "-", text, format );
	}

	void Append( string url, string text, string format )
	{
		if ( Tabs.Count == 0 ) Tab( Title );
		if ( Tabs.Count != Contents.Count + 1 ) throw new Exception( "Add another tab first." );
		if ( format != "markdown" && format != "html" ) throw new Exception( "Expected html or markdown." );
		if ( string.IsNullOrWhiteSpace( text ) ) text = "No local content is available for this page.";
		_size += text.Length;
		if ( text.Length > 4096 || _size > MaximumContent ) throw new Exception( "The reader holds " + MaximumContent + " characters across five tabs." );
		Urls.Add( url );
		Formats.Add( format );
		Contents.Add( text );
		Websites.Add( "" );
	}

	/// <summary>Gives the page added last a button that opens this site. Not trusted or empty: no button.</summary>
	public void Website( string url )
	{
		if ( Contents.Count == 0 || Tabs.Count != Contents.Count ) throw new Exception( "Add the page before its website." );
		Websites[Websites.Count - 1] = url.Length <= 512 && SBTrustedList.Trusted( url, _domains ) ? url : "";
	}

	public bool Ready() => Tabs.Count >= 1 && Tabs.Count <= MaximumTabs && Tabs.Count == Contents.Count && Tabs.Count == Formats.Count && Tabs.Count == Urls.Count;

	public static bool HasImageMarkup( string text ) => text.Contains( "![" ) || text.IndexOf( "<img", StringComparison.OrdinalIgnoreCase ) >= 0;

	// Only disclose approved addresses actually embedded in this message, never the server's domain list.
	public void AdmitImages( string domains )
	{
		Images.Clear();
		if ( string.IsNullOrEmpty( domains ) ) return;
		for ( int i = 0; i < Contents.Count && Images.Count < MaximumImages; i++ )
		{
			var text = Contents[i];
			if ( Formats[i] != "markdown" || !HasImageMarkup( text ) ) continue;
			var document = SBMarkdown.Read( text );
			foreach ( var block in document.Blocks )
			{
				if ( Images.Count >= MaximumImages ) break;
				if ( block.Kind == "tr" )
				{
					foreach ( var cell in block.Cells ) AdmitLine( cell, document, domains );
				}
				else if ( block.Kind != "code" && block.Kind != "html" ) AdmitLine( block.Text, document, domains );
			}
		}
	}

	void AdmitLine( string line, SBMarkdown document, string domains )
	{
		if ( Images.Count >= MaximumImages || string.IsNullOrEmpty( line ) ) return;
		foreach ( var span in SBMarkdownInline.Read( line, document.References ) )
		{
			if ( string.IsNullOrEmpty( span.Image ) || !Allowed( span.Image, domains ) || Images.Contains( span.Image ) ) continue;
			Images.Add( span.Image );
			if ( Images.Count >= MaximumImages ) return;
		}
	}

	public string Encode()
	{
		if ( !Ready() ) throw new Exception( "Add a document to every tab before showing the reader." );
		var obj = new JsonObject();
		obj["title"] = JsonValue.Create( Title ); obj["delay"] = JsonValue.Create( Delay );
		obj["tabs"] = SuperuserJson.TextArray( Tabs ); obj["contents"] = SuperuserJson.TextArray( Contents );
		obj["urls"] = SuperuserJson.TextArray( Urls ); obj["formats"] = SuperuserJson.TextArray( Formats );
		// Optional fields leave legacy packets and unstyled readers unchanged. A broken theme never costs a page.
		if ( Style is not null )
		{
			try { obj["style"] = JsonValue.Create( Style.Encode() ); }
			catch ( Exception ) { Style = null; }
		}
		if ( !string.IsNullOrEmpty( DismissKey ) && SBChatText.Clean( DismissKey, 128 ) == DismissKey ) obj["dismiss"] = JsonValue.Create( DismissKey );
		if ( Automatic ) obj["automatic"] = JsonValue.Create( true );
		if ( Images.Count != 0 ) obj["images"] = SuperuserJson.TextArray( Images );
		foreach ( var site in Websites )
			if ( site != "" ) { obj["websites"] = SuperuserJson.TextArray( Websites ); break; }
		return obj.ToJsonString();
	}

	public static SBPageBundle Decode( string packet )
	{
		if ( packet is null || packet.Length > MaximumPacket ) return null;
		var obj = SuperuserJson.Parse( packet );
		var page = new SBPageBundle();
		page.Start( SuperuserJson.Text( obj, "title", 64, "page" ), SuperuserJson.Long( obj, "delay", "page" ), "" );
		if ( obj.ContainsKey( "style" ) )
		{
			try { page.Style = SBReaderStyle.Read( SuperuserJson.Text( obj, "style", SBReaderStyle.Limit, "page" ) ); }
			catch ( Exception ) { page.Style = null; }
		}
		if ( obj.ContainsKey( "dismiss" ) )
		{
			page.DismissKey = SuperuserJson.Text( obj, "dismiss", 128, "page" );
			if ( SBChatText.Clean( page.DismissKey, 128 ) != page.DismissKey ) return null;
		}
		page.Automatic = obj.ContainsKey( "automatic" ) && obj["automatic"].GetValue<bool>();
		if ( obj.ContainsKey( "images" ) )
		{
			page.Images = SuperuserJson.Texts( obj, "images", MaximumImages, 512, "page" );
			foreach ( var url in page.Images ) if ( SBWebPolicy.DocumentHost( url ) == "" ) return null;
		}
		var tabs = SuperuserJson.Texts( obj, "tabs", MaximumTabs, 28, "page" );
		var urls = SuperuserJson.Texts( obj, "urls", MaximumTabs, 512, "page" );
		var contents = SuperuserJson.Texts( obj, "contents", MaximumTabs, 4096, "page" );
		var formats = SuperuserJson.Texts( obj, "formats", MaximumTabs, 8, "page" );
		if ( tabs.Count == 0 || tabs.Count != urls.Count || tabs.Count != contents.Count || tabs.Count != formats.Count ) return null;
		for ( int i = 0; i < tabs.Count; i++ )
		{
			page.Tab( tabs[i] );
			if ( urls[i] != "" && urls[i] != "-" && SBWebPolicy.DocumentHost( urls[i] ) == "" ) return null;
			page.Append( urls[i], contents[i], formats[i] );
		}
		if ( obj.ContainsKey( "websites" ) )
		{
			var sites = SuperuserJson.Texts( obj, "websites", MaximumTabs, 512, "page" );
			if ( sites.Count != tabs.Count ) return null;
			foreach ( var site in sites ) if ( site != "" && SBWebPolicy.Host( site ) == "" ) return null;
			page.Websites = sites;
		}
		return page;
	}
}
