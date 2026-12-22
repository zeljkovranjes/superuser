/// <summary>A separate screen keeps every followed surface below the game HUD regardless of local tag depth.</summary>
public sealed class SBFollowScreen : PanelComponent
{
	SBHub _hub;
	public bool Ready;

	public static SBFollowScreen Create( SBHub hub )
	{
		var holder = SBGuiScreen.Holder( hub, true );
		var screen = holder.Components.Create<SBFollowScreen>();
		screen._hub = hub;
		holder.Enabled = true;
		return screen;
	}

	protected override void OnTreeFirstBuilt()
	{
		base.OnTreeFirstBuilt();
		SBGuiScreen.Configure( Panel );
		Ready = true;
	}

	protected override void OnUpdate()
	{
		if ( !_hub.IsValid() || _hub.GameObject.IsDestroyed ) GameObject.Destroy();
	}
}
