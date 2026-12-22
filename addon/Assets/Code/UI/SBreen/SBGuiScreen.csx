/// <summary>A non-networked input-transparent root below the admin, confirmation and chat layers.</summary>
public sealed class SBGuiScreen : PanelComponent
{
	public SBHub Hub;
	public bool Ready;

	public static GameObject Holder( SBHub hub, bool followed )
	{
		var holder = hub.Scene.CreateObject( false );
		holder.Flags = holder.Flags | GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked | GameObjectFlags.Hidden;
		holder.Name = followed ? "Superuser followed surfaces" : "Superuser module surfaces";
		holder.NetworkMode = NetworkMode.Never;
		holder.Components.Create<ScreenPanel>().ZIndex = SBFollowSelection.ScreenLayer( followed );
		return holder;
	}

	public static SBGuiScreen Create( SBHub hub )
	{
		var holder = Holder( hub, false );
		var screen = holder.Components.Create<SBGuiScreen>();
		screen.Hub = hub;
		holder.Enabled = true;
		return screen;
	}

	public static void Configure( Sandbox.UI.Panel root )
	{
		SuperuserTooltip.Suppress( root );
		root.Style.Position = PositionMode.Absolute;
		root.Style.Width = Length.Percent( 100 );
		root.Style.Height = Length.Percent( 100 );
		root.Style.PointerEvents = PointerEvents.None;
	}

	protected override void OnTreeFirstBuilt()
	{
		base.OnTreeFirstBuilt();
		Configure( Panel );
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
