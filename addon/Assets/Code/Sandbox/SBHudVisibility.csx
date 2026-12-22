/// <summary>Breen 1.0.16 binds a ref parameter on the script but leaves IHudEvents mapped to the
/// default method. Mask the transient draw data after Sandbox updates it. The native components
/// repopulate these fields from player preferences every frame, including the first frame after release.</summary>
public static class SBHudVisibility
{
	public static HudElement Apply( Scene scene, HudElement mask )
	{
		var requested = mask & (HudElement.Vitals | HudElement.Ammo | HudElement.Inventory | HudElement.InteractionHints);
		if ( requested == HudElement.None ) return HudElement.None;
		var layer = scene.Get<Sandbox.HudLayer>();
		if ( layer is null || !layer.IsValid() || layer.Canvas is null || !layer.Canvas.IsValid() ) return requested;
		var canvas = layer.Canvas;
		var missing = HudElement.None;
		var counters = requested & (HudElement.Vitals | HudElement.Ammo);
		if ( counters != HudElement.None )
		{
			var section = canvas.Section<Sandbox.VitalsSection>( false );
			if ( section is null ) missing |= counters;
			else
			{
				var readout = section.Data;
				if ( (mask & HudElement.Vitals) != HudElement.None ) readout.ShowVitals = false;
				if ( (mask & HudElement.Ammo) != HudElement.None ) readout.ShowAmmo = false;
				section.Data = readout;
			}
		}
		if ( (mask & HudElement.Inventory) != HudElement.None )
		{
			var items = canvas.Section<Sandbox.InventorySection>( false );
			if ( items is null ) missing |= HudElement.Inventory;
			else items.Open = false;
		}
		if ( (mask & HudElement.InteractionHints) != HudElement.None )
		{
			var hints = canvas.Section<Sandbox.PressableSection>( false );
			if ( hints is null ) missing |= HudElement.InteractionHints;
			else hints.Hint = null;
		}
		return missing;
	}

	public static string Area( string element )
	{
		if ( element == "feed" ) return "killfeed";
		if ( element == "toolinfopanel" ) return "toolinfo";
		if ( element == "nameplate" ) return "nameplates";
		if ( element == "pickupfeed" ) return "pickups";
		if ( element == "ownerlabel" || element == "scoreboard" || element == "notices" ) return element;
		return "";
	}
}
