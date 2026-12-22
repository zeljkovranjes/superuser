/// <summary>One declaration on a mounted page. The settings feed, not the view feed, owns its membership.</summary>
public sealed class SBPageSettings
{
	string _module;
	string _kind;
	string _title;
	Sandbox.UI.Panel _host;
	SuperuserSettingsGroup _group;
	Dictionary<string, string> _keys;
	Dictionary<string, SuperuserSettingsItem> _items = new Dictionary<string, SuperuserSettingsItem>();
	public bool Deferred;

	public SBPageSettings( Sandbox.UI.Panel parent, SBViewWire node, string title, string scope )
	{
		_module = node.Module;
		_kind = node.Kind;
		_title = title;
		if ( _kind == "ui.settings" )
		{
			_host = parent.AddChild<Sandbox.UI.Panel>( "sb-stack settings-workspace sb-settings-card" );
			_host.StyleSheet.Load( "/Code/UI/Settings/SuperuserSettings.scss" );
			parent = _host;
		}
		else _keys = new Dictionary<string, string>();
		_group = new SuperuserSettingsGroup( parent, "module/" + _module, _module, title, "sbreen/" + _module + "/" + scope, "" );
		if ( _kind != "ui.settings" ) _group.Panel.AddClass( "sb-list-group" );
		_host ??= _group.Panel;
	}

	public bool AdjacentAssets( Sandbox.UI.Panel parent ) => (_kind == "ui.assetList" || _kind == "ui.asset_picker")
		&& parent.ChildrenCount > 0 && parent.GetChild( parent.ChildrenCount - 1, false ) == _host;

	public void Include( string name, string catalog ) => _keys[_module + "." + name] = catalog;

	bool Matches( SuperuserMenuSetting setting )
	{
		if ( setting is null || setting.Module != _module ) return false;
		if ( _keys is null ) return setting.Group == _title && setting.ListUI != "rule_list";
		if ( !_keys.ContainsKey( setting.Key ) ) return false;
		if ( _kind == "ui.rule_list" ) return setting.ListUI == "rule_list";
		var catalog = _keys[setting.Key];
		return setting.Kind == "list" && (catalog == "" || setting.ListUI == "asset_picker" && setting.Catalog == catalog);
	}

	bool Add( SuperuserMenuSetting setting )
	{
		if ( !Matches( setting ) || _items.ContainsKey( setting.Key ) ) return false;
		var item = _group.Register( setting );
		_items[setting.Key] = item;
		if ( _kind != "ui.rule_list" )
		{
			if ( _kind == "ui.settings" ) _group.BindRow( item );
			else item.Bind( SuperuserMenuSettingRow.Make( setting, _group.Panel ), "" );
			item.UpdateMarker();
		}
		return true;
	}

	public bool Refresh( List<SuperuserMenuSetting> settings )
	{
		Deferred = false;
		var changed = false;
		var discarded = false;
		for ( int i = _group.Items.Count - 1; i >= 0; i-- )
		{
			var item = _group.Items[i];
			var next = SuperuserModulesDetail.Setting( settings, item.Key );
			if ( next is not null && next.Module == _module && next.Kind == item.Setting.Kind )
			{
				// Lists refresh saved entries independently of the field for the next entry.
				var matches = Matches( next );
				if ( matches && (next.Kind == "list" || !item.Editing) && item.Refresh( next ) )
				{
					if ( item.Row is not null ) item.UpdateMarker();
					continue;
				}
				if ( item.Editing )
				{
					if ( !matches || !item.SameDefinition( next ) || item.Setting.Value != next.Value ) Deferred = true;
					continue;
				}
			}
			if ( item.PendingEdit ) discarded = true;
			if ( item.Row is not null )
			{
				_group.Panel.Rows.Remove( item.Row );
				item.Row.Delete( true );
			}
			_items.Remove( item.Key );
			_group.Items.RemoveAt( i );
			changed = true;
		}
		if ( _keys is null )
		{
			foreach ( var setting in settings ) if ( Add( setting ) ) changed = true;
		}
		else foreach ( var key in _keys.Keys ) if ( Add( SuperuserModulesDetail.Setting( settings, key ) ) ) changed = true;
		if ( discarded ) SuperuserToasts.Show( _host, "A setting was removed or changed type. Its edit was discarded.", "warn", "", null );
		_host.SetClass( "hidden", _items.Count == 0 );
		if ( changed && _kind == "ui.rule_list" && _items.Count > 0 ) _group.Show( null, false, null );
		return changed;
	}
}
