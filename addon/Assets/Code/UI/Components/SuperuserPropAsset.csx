/// <summary>The spawn identifier, not its title or URL, is the value used for enforcement.</summary>
public sealed class SuperuserPropAsset
{
	public string Key { get; private set; }
	public string Title { get; private set; }
	public string Thumb { get; set; } = "";
	public string Icon { get; set; } = "";
	public string Subtitle { get; set; } = "";
	public string Category { get; set; } = "";
	public string Badge { get; set; } = "";
	public bool Disabled { get; set; }
	public bool Manual { get; set; }
	public bool Listed { get; set; }
	string _search;
	public string Search
	{
		get
		{
			_search ??= (Title + " " + Key).ToLowerInvariant();
			return _search;
		}
	}

	public SuperuserPropAsset( string key, string title )
	{
		Key = key;
		Title = string.IsNullOrWhiteSpace( title ) ? key : title;
	}

	// The package adapter owns online URLs. A script or network record may only name a local image.
	public static SuperuserPropAsset Display( JsonObject row )
	{
		var id = SBPickerItem.Id( SuperuserJson.Text( row, "id", 256, "picker" ) );
		var asset = new SuperuserPropAsset( id, SBChatText.Clean( SuperuserMenuHostRows.Text( row, "label" ), 128 ) );
		asset.Manual = SuperuserMenuHostRows.Bool( row, "manual" );
		asset.Disabled = SuperuserMenuHostRows.Bool( row, "disabled" );
		asset.Icon = SBPickerItem.Icon( SuperuserMenuHostRows.Text( row, "icon" ) );
		asset.Thumb = SBPickerItem.Image( SuperuserMenuHostRows.Text( row, "thumbnail" ) );
		asset.Subtitle = SBChatText.Clean( SuperuserMenuHostRows.Text( row, "subtitle" ), 256 );
		asset.Category = SBChatText.Clean( SuperuserMenuHostRows.Text( row, "category" ), 48 );
		asset.Badge = SBChatText.Clean( SuperuserMenuHostRows.Text( row, "badge" ), 32 );
		return asset;
	}

	public static SuperuserPropAsset From( Package package )
	{
		var asset = new SuperuserPropAsset( package.FullIdent.ToLowerInvariant(), package.Title );
		asset.Thumb = package.Thumb ?? "";
		return asset;
	}
}
