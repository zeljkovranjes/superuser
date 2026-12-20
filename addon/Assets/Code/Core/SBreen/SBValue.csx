public sealed class SBValue
{
	public readonly string Kind;
	public readonly string Text;
	public readonly bool IsPlayer;
	// Derived only from immutable text; values never carry host objects.
	public int PackedCount = -1;
	public bool HasNumber;
	public double ParsedNumber;
	public List<SBValue> Items;
	public Dictionary<string, SBValue> Fields;

	public SBValue( string kind, string text )
	{
		Kind = kind;
		Text = text ?? "";
		IsPlayer = kind == "player" && SuperuserSteamId.IsValid( Text );
	}
}
