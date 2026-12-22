/// <summary>Addon API. A player report, as it was when the event happened.</summary>
public sealed class SuperuserReportInfo
{
	public string Id { get; private set; }

	/// <summary>The Steam ID of the player who sent it.</summary>
	public string Reporter { get; private set; }

	/// <summary>The Steam ID of the reported player.</summary>
	public string SteamId { get; private set; }
	public string Text { get; private set; }

	/// <summary>open, handled or dismissed.</summary>
	public string State { get; private set; }

	/// <summary>The Steam ID of the staff member who closed it; "" while it is open.</summary>
	public string ClosedBy { get; private set; }

	internal SuperuserReportInfo( SuperuserReport report )
	{
		Id = report.Id;
		Reporter = report.Reporter;
		SteamId = report.Target;
		Text = report.Text;
		State = report.State == SuperuserReportState.Open ? "open" : report.State == SuperuserReportState.Handled ? "handled" : "dismissed";
		ClosedBy = report.ClosedBy ?? "";
	}
}
