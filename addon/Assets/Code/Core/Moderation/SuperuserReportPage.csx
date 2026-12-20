/// <summary>Newest visible matches. Keep only one page, clamping a request past the end to the last page.</summary>
public sealed class SuperuserReportPage
{
	public List<SuperuserReport> Items { get; private set; } = new List<SuperuserReport>();
	public int Open { get; set; }
	public int Total { get; private set; }
	public int Page { get; private set; }
	public int Pages => Math.Max( 1, (Total + SuperuserModerationLedger.PageSize - 1) / SuperuserModerationLedger.PageSize );

	public void Add( SuperuserReport report, int requested )
	{
		var page = Total / SuperuserModerationLedger.PageSize;
		Total++;
		if ( page > requested ) return;
		if ( page != Page ) Items.Clear();
		Page = page;
		Items.Add( report );
	}
}
