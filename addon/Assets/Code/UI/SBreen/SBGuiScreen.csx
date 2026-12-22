/// <summary>A non-networked input-transparent root below the admin, confirmation and chat layers.</summary>
public sealed class SBGuiScreen : PanelComponent
{
	public SBHub Hub;
	public bool Ready;

	public static SBGuiScreen Create( SBHub hub )
	{
		var holder = hub.Scene.CreateObject( false );
		holder.Flags = holder.Flags | GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked | GameObjectFlags.Hidden;
		holder.Name = "Superuser module surfaces";
		holder.NetworkMode = NetworkMode.Never;
		holder.Components.Create<ScreenPanel>().ZIndex = SBChatLayout.Layer - 2;
		var screen = holder.Components.Create<SBGuiScreen>();
		screen.Hub = hub;
		holder.Enabled = true;
		return screen;
	}

	protected override void OnTreeFirstBuilt()
	{
		base.OnTreeFirstBuilt();
		SuperuserTooltip.Suppress( Panel );
		Panel.Style.Position = PositionMode.Absolute;
		Panel.Style.Width = Length.Percent( 100 );
		Panel.Style.Height = Length.Percent( 100 );
		Panel.Style.PointerEvents = PointerEvents.None;
		Ready = true;
	}

	protected override void OnPreRender()
	{
		if ( Ready && Hub.IsValid() && !Hub.GameObject.IsDestroyed ) Hub.Gui.Follows.Draw( Panel );
	}

	protected override void OnUpdate()
	{
		if ( Hub is null || !Hub.IsValid() || Hub.GameObject.IsDestroyed ) GameObject.Destroy();
	}
}
