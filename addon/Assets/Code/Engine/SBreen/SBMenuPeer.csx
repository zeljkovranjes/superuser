public sealed class SBMenuPeer
{
	public Dictionary<string, SBMenuOffer> Offers = new Dictionary<string, SBMenuOffer>();
	public SBWindowLimit Clicks = new SBWindowLimit( 8, 1 );
	public SBWindowLimit Typing = new SBWindowLimit( 4, 1 );
	public double TypingUntil;
	public bool Listening;

	public void Refresh( SBHub hub, Connection caller, string actor, SBInstance script )
	{
		var list = script.Program.GameEntries;
		if ( list.Count == 0 ) return;
		var id = script.Program.Id;
		var mask = 0;
		for ( var i = 0; i < list.Count; i++ ) if ( SBMenuOffer.Allowed( script, actor, list[i] ) ) mask |= 1 << i;
		if ( Offers.ContainsKey( id ) )
		{
			if ( Offers[id].Mask == mask && Offers[id].Script == script ) return;
			Offers.Remove( id );
			if ( mask == 0 ) SBMenuService.Send( hub, caller, id, "", null );
		}
		if ( mask == 0 ) return;
		var offer = new SBMenuOffer { Script = script, Mask = mask };
		Offers[id] = offer;
		SBMenuService.Send( hub, caller, id, offer.Packet(), null );
	}
}
