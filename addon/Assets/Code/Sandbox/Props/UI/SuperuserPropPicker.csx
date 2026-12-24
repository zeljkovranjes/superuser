/// <summary>One independent, resizable window per block-list, even after returning to the module page.</summary>
public sealed class SuperuserPropPicker : SuperuserListPicker
{
	string _catalogKind;

	public override bool Handles( string key )
	{
		if ( !key.StartsWith( "catalog." ) ) return false;
		var kind = key.Substring( 8 );
		if ( kind != "models" && kind != "entities" && kind != "prefabs" && kind != "tools" && kind != "weapons" && kind != "inputs" && kind != "exempt" ) return false;
		_catalogKind = kind;
		return true;
	}

	SuperuserPropCatalog _catalog;
	SuperuserPropBlocks _listed;
	int _scanned;
	float _lastQuery;

	public override string Hint( string key )
	{
		var kind = _catalogKind;
		if ( kind == "exempt" ) return "Add tool class (e.g. weld, stacker)...";
		if ( kind == "inputs" ) return "Add wire input (e.g. PointLightEntity.TurnOn)...";
		return "Search " + kind;
	}

	public override string EntryKey( string key, string item ) => _catalogKind == "exempt"
		? SuperuserPropProtectionBlocklist.ExemptionKey( item ) : item.ToLowerInvariant();

	public override void Begin( string key, string listed )
	{
		var kind = _catalogKind;
		// Keep the snapshot across keystrokes, not indefinitely across changes to the installed content.
		if ( _catalog is null || RealTime.Now - _lastQuery > 15f )
		{
			_catalog = new SuperuserPropCatalog( kind );
			_listed = new SuperuserPropBlocks( kind, false );
		}
		_lastQuery = RealTime.Now;
		_listed.Read( listed );
		_scanned = 0;
	}

	public override bool Choices( string key, string query, List<SuperuserSuggestion> items )
	{
		if ( !_catalog.Ready ) _catalog.Update();
		var assets = _catalog.Items;
		var end = Math.Min( assets.Count, _scanned + 512 );
		var until = DateTime.UtcNow.Ticks + 10000;
		while ( _scanned < end && items.Count < 8 )
		{
			var asset = assets[_scanned++];
			if ( asset.Key.Length <= _listed.Limit && (query == "" || asset.Search.Contains( query )) && _listed.Stored( asset.Key ) == "" && !_listed.Covered( asset.Key ) )
			{
				var item = new SuperuserSuggestion();
				item.Key = asset.Key;
				item.Name = asset.Title;
				item.Sub = item.Name == item.Key ? "" : item.Key;
				items.Add( item );
			}
			if ( DateTime.UtcNow.Ticks >= until ) break;
		}
		return items.Count == 8 || (_catalog.Ready && _scanned == assets.Count);
	}

	public override void Open( Sandbox.UI.Panel owner, string key )
	{
		var root = SuperuserMenuSections.Root( owner );
		if ( root is null ) return;
		var kind = _catalogKind;
		var setting = SuperuserModulesDetail.Setting( root.Data.Settings(), key );
		if ( setting is null ) return;
		Browse( owner, setting, kind, null );
	}

	public override void OpenDraft( Sandbox.UI.Panel owner, SuperuserMenuSetting setting, System.Action<string> changed )
	{
		Browse( owner, setting, _catalogKind, changed );
	}

	static void Browse( Sandbox.UI.Panel owner, SuperuserMenuSetting setting, string kind, System.Action<string> changed )
	{
		var catalog = new SuperuserPropCatalog( kind );
		System.Func<bool> advance = () => { catalog.Update(); return catalog.Ready; };
		if ( changed is null ) SuperuserAssetPickerModal.Open( owner, setting, kind, catalog.Items, advance );
		else SuperuserAssetPickerModal.OpenDraft( owner, setting, kind, catalog.Items, advance, changed );
	}
}
