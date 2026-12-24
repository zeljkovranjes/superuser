/// <summary>Local suggestions shared by settings and rank drafts, with a separate server-list browser.</summary>
public class SuperuserListPicker
{
	public virtual bool Handles( string key ) => false;
	public virtual void Open( Sandbox.UI.Panel owner, string key ) { }

	/// <summary>A local list; never route a draft through a server setting key.</summary>
	public virtual void OpenDraft( Sandbox.UI.Panel owner, SuperuserMenuSetting setting, System.Action<string> changed )
	{
		SuperuserAssetPickerModal.OpenDraft( owner, setting, setting.Catalog, new List<SuperuserPropAsset>(), null, changed );
	}

	public virtual string Hint( string key ) => "Search installed items";
	public virtual string EntryKey( string key, string item ) => item.ToLowerInvariant();
	public virtual void Begin( string key, string listed ) { }

	/// <summary>Append to this request's results. Return false to continue on the next visible frame.</summary>
	public virtual bool Choices( string key, string query, List<SuperuserSuggestion> items ) => true;

	/// <summary>A module may select a catalog, never a script class or an alternate destination setting.</summary>
	public static SuperuserListPicker Catalog( string kind )
	{
		if ( kind == "registered_tools" ) return Find( "catalog.exempt" );
		if ( kind != "models" && kind != "entities" && kind != "prefabs" && kind != "tools" && kind != "weapons" && kind != "inputs" ) return null;
		return Find( "catalog." + kind );
	}

	public static SuperuserListPicker Find( string key )
	{
		var seen = 0;
		foreach ( var type in TypeLibrary.GetTypes<SuperuserListPicker>() )
		{
			if ( ++seen > 128 ) break;
			var name = type.ToString();
			if ( name == "SuperuserListPicker" ) continue;
			try
			{
				var picker = TypeLibrary.Create<SuperuserListPicker>( name );
				if ( picker is not null && picker.Handles( key ) ) return picker;
			}
			catch ( Exception e ) { Log.Warning( "Superuser list picker " + name + ": " + e.Message ); }
		}
		return null;
	}
}

/// <summary>The shared field owns debounce and keyboard navigation. Only the focused field advances its catalog.</summary>
public sealed class SuperuserListSuggestions
{
	SuperuserListPicker _picker;
	SuperuserSuggestField _field;
	string _key;
	string _asked;
	string _query;
	List<SuperuserSuggestion> _items = new List<SuperuserSuggestion>();

	public SuperuserListSuggestions( SuperuserListPicker picker, SuperuserSuggestField field, string key, System.Func<string> current )
	{
		_picker = picker;
		_field = field;
		_key = key;
		field.Placeholder = SuperuserLocale.Text( picker.Hint( key ) );
		field.Limit( SuperuserSettingDefinition.MaximumBlocklistItemLength );
		System.Action<string> ask = typed =>
		{
			_asked = typed;
			_query = typed.Trim().ToLowerInvariant();
			_items.Clear();
			_picker.Begin( _key, current() );
		};
		field.Asked = ask;
	}

	public void Update()
	{
		if ( _asked is null ) return;
		if ( !_field.HasFieldFocus || _field.Text.TrimStart() != _asked )
		{
			_asked = null;
			return;
		}
		var before = _items.Count;
		var done = _picker.Choices( _key, _query, _items );
		if ( (before == 0 && _items.Count > 0) || done ) _field.Show( _asked, _items );
		if ( done ) _asked = null;
	}
}
