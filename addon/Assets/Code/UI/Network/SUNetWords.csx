/// <summary>Times and counts of the network in words.</summary>
public static class SUNetWords
{
	/// <summary>"4s ago", "3 min ago"; "never" for 0.</summary>
	public static string Ago( long ticks )
	{
		if ( ticks <= 0 ) return SuperuserLocale.Text( "never" );
		return Since( (DateTime.UtcNow.Ticks - ticks) / 10000000L );
	}

	public static string Since( long seconds )
	{
		var passed = Math.Max( 0L, seconds );
		if ( passed < 60 ) return passed + "s ago";
		if ( passed < 3600 ) return passed / 60 + " min ago";
		return passed < 86400 ? passed / 3600 + " h ago" : passed / 86400 + " d ago";
	}

	/// <summary>"2h 14m".</summary>
	public static string Length( long seconds )
	{
		if ( seconds < 60 ) return seconds + "s";
		if ( seconds < 3600 ) return seconds / 60 + "m";
		return seconds < 86400 ? seconds / 3600 + "h " + seconds % 3600 / 60 + "m" : seconds / 86400 + "d " + seconds % 86400 / 3600 + "h";
	}

	public static string Interval( long ms ) => ms <= 0 ? "" : ms % 1000 == 0 ? ms / 1000 + "s" : (ms / 1000.0).ToString( "0.#" ) + "s";

	public static string Mode( string mode ) => mode == "cf_free" ? "Cloudflare Free" : mode == "cf_paid" ? "Cloudflare Paid" : "Self-Hosted";

	/// <summary>A gamemode's ident without its org.</summary>
	public static string Game( string ident )
	{
		var dot = ident.LastIndexOf( '.' );
		return (dot < 0 ? ident : ident.Substring( dot + 1 )).ToTitleCase();
	}

	/// <summary>Where a command for another server stands: "Queued", "Executing on X", …</summary>
	public static string Order( string state, string server )
	{
		switch ( state )
		{
			case "signin": return "Sign in with Steam";
			case "sending": return "Sending";
			case "waiting": return "Confirm in the Steam overlay";
			case "queued": return "Queued";
			case "running": return "Executing on " + server;
			case "succeeded": return "Done";
			case "expired": return "Expired";
			case "cancelled": return "Cancelled";
		}
		return "Failed";
	}

	public static string OrderTone( string state ) => state == "succeeded" ? "ok" : state == "failed" || state == "expired" ? "error" : state == "cancelled" ? "muted" : state == "signin" || state == "waiting" ? "warn" : "pending";

	public static Sandbox.UI.Label Text( Sandbox.UI.Panel parent, string text, string style )
	{
		var label = parent.AddChild( new Sandbox.UI.Label( text == "" ? "" : SuperuserLocale.Text( text ) ) );
		label.AddClass( style );
		return label;
	}

	public static SuperuserButton Button( Sandbox.UI.Panel parent, string label, string kind, System.Action action ) =>
		parent.AddChild( new SuperuserButton( SuperuserLocale.Text( label ), kind, action ) );
}
