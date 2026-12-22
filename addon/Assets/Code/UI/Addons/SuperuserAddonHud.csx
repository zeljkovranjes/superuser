/// <summary>The HUD panels of external addons, on this machine only. Each fills the screen and lets the mouse through; the addon places its own content.</summary>
public sealed class SuperuserAddonHud : PanelComponent
{
	string _views = "";

	public static SuperuserAddonHud Create( Scene scene, string views )
	{
		var holder = scene.CreateObject( true );
		holder.Name = "Superuser addon HUD";
		holder.Flags = holder.Flags | GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked | GameObjectFlags.Hidden;
		// Over the game's HUD, under Superuser's menu (200)
		holder.Components.Create<ScreenPanel>().ZIndex = 140;
		var hud = holder.Components.Create<SuperuserAddonHud>();
		hud._views = views;
		return hud;
	}

	protected override void OnTreeFirstBuilt()
	{
		Cover( Panel );
		foreach ( var line in _views.Split( '\n' ) )
		{
			var parts = line.Split( '|' );
			if ( parts.Length != 3 ) continue;
			var slot = Panel.AddChild<Sandbox.UI.Panel>();
			Cover( slot );
			var panel = SuperuserAddonMount.Add( slot, parts[0], parts[2], "", true );
			if ( panel is null ) slot.Delete( true );
			else Cover( panel );
		}
	}

	static void Cover( Sandbox.UI.Panel panel )
	{
		panel.Style.Position = PositionMode.Absolute;
		panel.Style.Left = Length.Percent( 0f );
		panel.Style.Top = Length.Percent( 0f );
		panel.Style.Width = Length.Percent( 100f );
		panel.Style.Height = Length.Percent( 100f );
		panel.Style.PointerEvents = PointerEvents.None;
	}
}
