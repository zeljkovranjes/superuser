/// <summary>One parsed host action. Keys, values and selectors have independent limits.</summary>
public sealed class SBGuiPush
{
	public bool All;
	public string Player, Key, Value;
	public int Op;

	int _bit;

	public SBGuiPush( SBGuiDefinition definition, string name, List<SBValue> args, Dictionary<string, SBValue> named )
	{
		All = name == "gui.pushAll";
		Player = All ? "" : SBDataValue.Handle( args[0] );
		Key = args[All ? 0 : 1].Text;
		Op = name == "gui.show" ? 1 : name == "gui.hide" ? 2 : 3;
		Value = Op == 3 ? SBGuiGrant.SingleLine( args[args.Count - 1].Text ) : "";
		if ( !SBGuiGrant.Payload( Key, Value ) ) throw new Exception( "Invalid GUI push." );
		var surface = Op != 3 ? Key : named is not null && named.ContainsKey( "surface" ) ? named["surface"].Text : null;
		if ( surface is null )
		{
			if ( definition.Mixed ) throw new Exception( "A GUI push requires a surface in this module." );
		}
		else
		{
			if ( !definition.Surfaces.ContainsKey( surface ) ) throw new Exception( "Invalid GUI push surface." );
			_bit = definition.Surfaces[surface].Bit;
		}
	}

	public bool Permits( string viewer, int mask ) => (All || viewer == Player) && (mask & SBGuiGrant.SurfaceBits) != 0 && (mask & _bit) == _bit;
}
