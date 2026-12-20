/// <summary>Local preferences only. Stored URLs are identifiers, never fetch targets or trusted allow-list entries.</summary>
public sealed class SBChatTrayPrefs
{
	const int MaxFavorites = 32;
	const string GifKey = "chat/gif-stars";
	const string CollapseKey = "chat/collapse-gifs";
	const string UsedKey = "chat/reactions/";
	static readonly SBChatTrayPrefs Local = new SBChatTrayPrefs();
	bool _ready;
	Dictionary<string, int> _uses;
	Dictionary<string, string> _titles = new Dictionary<string, string>();
	public List<string> Images = new List<string>();
	public bool Collapse;
	public int Revision;

	public static SBChatTrayPrefs Read()
	{
		if ( Local._ready ) return Local;
		var ui = SuperuserUiSystem.Current();
		if ( ui is null ) return Local;
		var memory = ui.UiMemory;
		Local.Collapse = memory.ReadFlag( CollapseKey, false );
		foreach ( var item in memory.Read( GifKey, "" ).Split( '\n' ) )
		{
			if ( Local.Images.Count >= MaxFavorites ) break;
			var pair = item.Split( '\t' );
			var url = pair[0];
			if ( url.Length > SBMediaPolicy.MaxUrl || !url.StartsWith( "https://" ) || Local.Images.Contains( url ) ) continue;
			Local.Images.Add( url );
			if ( pair.Length > 1 ) Local._titles[url] = SBChatText.Clean( pair[1], 64 );
		}
		Local._ready = true;
		return Local;
	}

	public void SetCollapse( bool on )
	{
		Collapse = on;
		SuperuserUiMemory.SetFlag( CollapseKey, on );
		SuperuserUiMemory.Flush( true );
	}

	public bool Starred( string id ) => Images.Contains( id );

	public string Title( string url ) => _titles.ContainsKey( url ) ? _titles[url] : "";

	public void Toggle( string id, string title )
	{
		if ( Images.Remove( id ) ) _titles.Remove( id );
		else
		{
			if ( Images.Count >= MaxFavorites )
			{
				_titles.Remove( Images[Images.Count - 1] );
				Images.RemoveAt( Images.Count - 1 );
			}
			Images.Insert( 0, id );
			_titles[id] = title;
		}
		Revision++;
		var items = new List<string>();
		foreach ( var url in Images ) items.Add( url + "\t" + Title( url ) );
		SuperuserUiMemory.Set( GifKey, string.Join( "\n", items ) );
		SuperuserUiMemory.Flush( true );
	}

	public void Used( string raw )
	{
		var name = SBEmotes.Name( raw );
		if ( name == "" ) return;
		var key = UsedKey + name;
		var count = Math.Min( 999999999, SuperuserUiMemory.GetNumber( key, 0 ) + 1 );
		if ( _uses is not null ) _uses[name] = count;
		SuperuserUiMemory.SetNumber( key, count );
		SuperuserUiMemory.Flush( true );
	}

	public List<string> Wheel()
	{
		if ( _uses is null )
		{
			_uses = new Dictionary<string, int>();
			var ui = SuperuserUiSystem.Current();
			if ( ui is not null ) foreach ( var name in SBEmotes.All().Keys )
			{
				var count = ui.UiMemory.ReadNumber( UsedKey + name, 0 );
				if ( count > 0 ) _uses[name] = count;
			}
		}
		return SBEmotes.Wheel( _uses );
	}
}
