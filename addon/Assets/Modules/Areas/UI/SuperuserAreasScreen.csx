/// <summary>
/// The areas' own layer on this machine's screen (a client-only object with a ScreenPanel, never networked): the
/// welcome titles, and the area builder's help in a game without a HUD of its own to put it beside. Ignores the mouse.
/// </summary>
public sealed class SuperuserAreasScreen : PanelComponent
{
	string _title;
	string _subtitle;

	/// <summary>The layer's panel, made the first time it is asked for; null until the engine built it (ask again next frame).</summary>
	public static Sandbox.UI.Panel Root( Scene scene )
	{
		var screen = Find( scene );
		return screen is null ? null : screen.Panel;
	}

	/// <summary>This machine's layer, made the first time it is asked for; null in the editor's scene.</summary>
	public static SuperuserAreasScreen Find( Scene scene )
	{
		if ( scene is null || SuperuserHost.IsEditing( scene ) ) return null;
		foreach ( var screen in scene.GetAllComponents<SuperuserAreasScreen>() )
			if ( screen.IsValid() && !screen.GameObject.IsDestroyed ) return screen;
		var holder = scene.CreateObject( true );
		holder.Name = "Superuser areas screen";
		holder.Flags = holder.Flags | GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked | GameObjectFlags.Hidden;
		holder.NetworkMode = NetworkMode.Never;
		var panel = holder.Components.Create<ScreenPanel>();
		panel.ZIndex = 830;
		return holder.Components.Create<SuperuserAreasScreen>();
	}

	/// <summary>Shows a welcome title now, or as soon as the layer is built.</summary>
	public void Welcome( string title, string subtitle )
	{
		_title = title;
		_subtitle = subtitle;
	}

	protected override void OnUpdate()
	{
		if ( _title is null || Panel is null ) return;
		SuperuserAreasTitle.Add( Panel, _title, _subtitle ?? "" );
		_title = null;
	}

	protected override void OnTreeFirstBuilt()
	{
		var root = Panel;
		root.Style.Position = Sandbox.UI.PositionMode.Absolute;
		root.Style.Left = Sandbox.UI.Length.Percent( 0f );
		root.Style.Top = Sandbox.UI.Length.Percent( 0f );
		root.Style.Width = Sandbox.UI.Length.Percent( 100f );
		root.Style.Height = Sandbox.UI.Length.Percent( 100f );
		root.Style.PointerEvents = Sandbox.UI.PointerEvents.None;
	}
}
