using Sandbox;
using Sandbox.UI;
using System.Linq;

public abstract class YardDisplay : PanelComponent
{
	protected Label Text;
	protected YardHealth Player => Scene.GetAllComponents<YardHealth>().FirstOrDefault( p => p.Network.Owner == Connection.Local );
	protected virtual int Top => 28;

	protected override void OnTreeFirstBuilt()
	{
		base.OnTreeFirstBuilt();
		Panel.Style.Position = PositionMode.Absolute;
		Panel.Style.Left = 28;
		Panel.Style.Top = Top;
		Panel.Style.PointerEvents = PointerEvents.None;
		Text = Panel.AddChild<Label>();
		Text.Style.Set( "color", "white" );
		Text.Style.FontSize = 26;
	}
}

public sealed class YardVitals : YardDisplay
{
	protected override void OnUpdate()
	{
		if ( Text != null && Player is { } p ) Text.Text = $"HEALTH  {p.Health:0}";
	}
}

public sealed class YardAmmo : YardDisplay
{
	protected override int Top => 64;
	protected override void OnUpdate()
	{
		if ( Text != null && Player?.GetComponent<BaseInventoryComponent>()?.ActiveItem is BaseCombatWeapon gun ) Text.Text = $"{gun.GameObject.Name}  {gun.Clip1}";
	}
}

public sealed class YardScoreboard : YardDisplay
{
	protected override int Top => 106;
	protected override void OnUpdate()
	{
		if ( Text != null ) Text.Text = Input.Down( "Score" ) ? string.Join( "   ", Scene.GetAllComponents<YardHealth>().Select( p => $"{p.Network.Owner?.DisplayName}: {p.Signal}" ) ) : "Hold Tab for score";
	}
}
