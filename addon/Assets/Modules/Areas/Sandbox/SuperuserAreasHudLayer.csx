/// <summary>
/// Where the area builder's help goes on Sandbox: beside Sandbox's own HUD canvas, as the prop-zone builder's does, so
/// both builders share the HUD's scale and look the same. Null while Sandbox's HUD isn't there.
/// </summary>
public static class SuperuserAreasHudLayer
{
	public static Sandbox.UI.Panel Parent( Scene scene )
	{
		var layer = scene.Get<HudLayer>();
		if ( !layer.IsValid() || layer.Canvas is null || !layer.Canvas.IsValid ) return null;
		return layer.Canvas.Parent;
	}
}
