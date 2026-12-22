public static class SBMenuInventorySandbox
{
	public static void Collect( SuperuserSandboxAdapter adapter, SBMenuInventory inventory, string area )
	{
		if ( area == "tools" )
		{
			var tools = JsonNode.Parse( adapter.RegisteredTools() ).AsArray();
			foreach ( var item in tools ) inventory.Add( item["key"].GetValue<string>() );
		}
		if ( area == "events" ) foreach ( var spec in SBCatalog.All() )
		{
			if ( spec.Context != "event" ) continue;
			var name = spec.Name;
			if ( name.StartsWith( "editor." ) || name.StartsWith( "gui." ) || name.StartsWith( "preview." ) || name.StartsWith( "hook:" ) ) continue;
			inventory.Add( name );
		}
		if ( area == "weapons" || area == "entities" )
		{
			var source = new Sandbox.EntityListLocal();
			try
			{
				if ( area == "weapons" ) source.Category = "Weapon";
				System.Func<ScriptedEntity, bool> collect = entity =>
				{
					if ( entity is not null && entity.Prefab is not null ) inventory.Add( entity.Prefab.ResourcePath );
					return false;
				};
				source.Where = collect;
				source.LanguageChanged();
			}
			finally { source.Delete( true ); }
		}
		if ( area == "panels" )
		{
			var canvas = adapter.Scene.Get<Sandbox.HudLayer>()?.Canvas;
			if ( !canvas.IsValid() ) return;
			if ( canvas.Section<Sandbox.VitalsSection>( false ) is not null ) { inventory.Add( "vitals" ); inventory.Add( "ammo" ); }
			if ( canvas.Section<Sandbox.InventorySection>( false ) is not null ) inventory.Add( "inventory" );
			if ( canvas.Section<Sandbox.PressableSection>( false ) is not null ) inventory.Add( "hints" );
		}
		if ( area != "spawn" && area != "context" ) return;
		var host = adapter.Scene.Get<Sandbox.SpawnMenuHost>();
		if ( host?.Panel is null ) return;
		foreach ( var child in host.Panel.Descendants.Take( 2048 ) )
		{
			if ( area == "spawn" && child is Sandbox.UI.Tab tab ) inventory.Add( tab.Text );
			if ( area == "context" && child is Sandbox.UI.Menu menu )
			{
				inventory.Add( menu.Text );
				foreach ( var row in menu.Options.Take( 128 ) ) inventory.Add( row.Text );
			}
		}
		if ( area == "context" ) foreach ( var child in host.Panel.FindPopupPanel().Children )
		{
			if ( child is not Sandbox.UI.Popup popup || popup.PopupSource is not Sandbox.Inspector ) continue;
			foreach ( var row in popup.Children ) if ( row is Sandbox.UI.Menu option ) inventory.Add( option.Text );
		}
	}
}
