/// <summary>An answer whose punishments go into a book over several frames.</summary>
public sealed class SUNetPage
{
	public JsonArray Rows { get; set; }
	public int At { get; set; }
	public JsonObject Rest { get; set; }
	/// <summary>Where the book stands once all of it is in; 0 for a page of a full load.</summary>
	public long Cursor { get; set; }
}
