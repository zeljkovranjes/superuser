public sealed class SBPageBundle
{
	public string Title;
	public int Delay;
	string _domains;
	public List<string> Tabs = new List<string>();
	public List<string> Urls = new List<string>();
	public List<string> Formats = new List<string>();
	public List<string> Contents = new List<string>();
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
		if ( Tabs.Count >= 4 || Tabs.Count != Contents.Count ) throw new Exception( "Add one document per tab, up to four tabs." );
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
		if ( text.Length > 4096 || _size > 8192 ) throw new Exception( "The reader holds 8192 characters across four tabs." );
		Urls.Add( url );
		Formats.Add( format );
		Contents.Add( text );
	}

	public bool Ready() => Tabs.Count >= 1 && Tabs.Count <= 4 && Tabs.Count == Contents.Count && Tabs.Count == Formats.Count && Tabs.Count == Urls.Count;

	public string Encode()
	{
		if ( !Ready() ) throw new Exception( "Add a document to every tab before showing the reader." );
		var obj = new JsonObject();
		obj["title"] = JsonValue.Create( Title ); obj["delay"] = JsonValue.Create( Delay );
		obj["tabs"] = SuperuserJson.TextArray( Tabs ); obj["contents"] = SuperuserJson.TextArray( Contents );
		obj["urls"] = SuperuserJson.TextArray( Urls ); obj["formats"] = SuperuserJson.TextArray( Formats );
		return obj.ToJsonString();
	}

	public static SBPageBundle Decode( string packet )
	{
		if ( packet is null || packet.Length > 78000 ) return null;
		var obj = SuperuserJson.Parse( packet );
		var page = new SBPageBundle();
		page.Start( SuperuserJson.Text( obj, "title", 64, "page" ), SuperuserJson.Long( obj, "delay", "page" ), "" );
		var tabs = SuperuserJson.Texts( obj, "tabs", 4, 28, "page" );
		var urls = SuperuserJson.Texts( obj, "urls", 4, 512, "page" );
		var contents = SuperuserJson.Texts( obj, "contents", 4, 4096, "page" );
		var formats = SuperuserJson.Texts( obj, "formats", 4, 8, "page" );
		if ( tabs.Count == 0 || tabs.Count != urls.Count || tabs.Count != contents.Count || tabs.Count != formats.Count ) return null;
		for ( int i = 0; i < tabs.Count; i++ )
		{
			page.Tab( tabs[i] );
			if ( urls[i] != "" && urls[i] != "-" && SBWebPolicy.DocumentHost( urls[i] ) == "" ) return null;
			page.Append( urls[i], contents[i], formats[i] );
		}
		return page;
	}
}
