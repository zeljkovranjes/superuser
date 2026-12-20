/// <summary>Local-only layer below admin dialogs. No input when the roster is closed.</summary>
public sealed class SBRosterScreen : PanelComponent
{
	public bool Ready;
	public static SBRosterScreen CreateIn( Scene scene )
	{
		var holder = scene.CreateObject( true );
		holder.Name = "Superuser roster";
		holder.Flags = holder.Flags | GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked | GameObjectFlags.Hidden;
		holder.NetworkMode = NetworkMode.Never;
		holder.Components.Create<ScreenPanel>().ZIndex = 160;
		return holder.Components.Create<SBRosterScreen>();
	}

	protected override void OnTreeFirstBuilt()
	{
		base.OnTreeFirstBuilt();
		Panel.Style.Position = PositionMode.Absolute;
		Panel.Style.Width = Length.Percent( 100f );
		Panel.Style.Height = Length.Percent( 100f );
		Panel.Style.PointerEvents = PointerEvents.None;
		Ready = true;
	}
}
