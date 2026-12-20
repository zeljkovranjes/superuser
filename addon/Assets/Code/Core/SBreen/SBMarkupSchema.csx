/// <summary>The host grants only these text keys and prebuilt controls. Row and document grants are independent.</summary>
public sealed class SBMarkupSchema
{
	string _text;
	string _slots;
	string _rowText;
	string _rowSlots;
	public bool HasRows { get; private set; }
	// A composite host control may own the entire row's set of interactive children.
	public string ExclusiveRowSlot = "";

	public SBMarkupSchema( string text, string slots, string rowText, string rowSlots )
	{
		_text = "," + text + ",";
		_slots = "," + slots + ",";
		_rowText = "," + rowText + ",";
		_rowSlots = "," + rowSlots + ",";
		HasRows = rowText != "" || rowSlots != "";
	}

	public static SBMarkupSchema Empty() => new SBMarkupSchema( "", "", "", "" );

	string Scope( bool row, bool slot ) => row ? (slot ? _rowSlots : _rowText) : (slot ? _slots : _text);

	public string Names( bool row, bool slot )
	{
		var names = Scope( row, slot );
		return names.Substring( 1, names.Length - 2 );
	}

	// The reader accepts a single ASCII identifier, never a path, expression or comma list.
	public bool Allows( string key, bool row, bool slot ) => Scope( row, slot ).Contains( "," + key + "," );
}
