using static SBDataValue;
using static SuperuserArgumentParser;

sealed partial class TraceHost
{
	ProfileTrace profile;

	// Supply the viewer's journal page and collect the actual sBreen projections.
	// The engine, not this trace, handles visibility, archive lookup and moderation.
	sealed class ProfileTrace( TraceHost host )
	{
		readonly List<Dictionary<string, string>> journal = [];
		public readonly List<string[]> Rows = [];
		public readonly Dictionary<string, string> Metrics = [];
		public Dictionary<string, string> Latest => journal[0];
		public string Actor = "";
		public string Meter, Refusal;
		public double Score;
		bool more;

		public void Record( string id, string summary, string detail )
		{
			var fields = new Dictionary<string, string> { ["id"] = id, ["summary"] = summary, ["details"] = detail, ["actor"] = Actor };
			foreach ( var token in detail.Split( ' ' ) )
				if ( token.Split( '=', 2 ) is [var key, var value] ) fields.TryAdd( "detail:" + key, value );
			journal.Insert( 0, fields );
		}

		public void Alert( string id, string subtitle )
		{
			if ( Latest["id"] != id ) throw new Exception( "Alert attributed to a different observation" );
			Latest["subtitle"] = subtitle;
		}

		public SBValue Call( string name, List<SBValue> args )
		{
			switch ( name )
			{
				case "people.count": return Int( 1 );
				case "people.at": return host.Player;
				case "metrics.packetLoss": return Number( host.link.Loss );
				case "ui.subject": return Text( host.Player.Text );
				case "ui.entry":
					var index = (int)ReadInteger( args[0].Text );
					return Text( index < journal.Count ? journal[index].GetValueOrDefault( args[1].Text, "" ) : "" );
				case "ui.metric": Metrics.Add( args[0].Text, args[1].Text ); break;
				case "ui.meter": Meter = args[0].Text; Score = ReadNumber( args[1].Text ); break;
				case "ui.item": Rows.Add( args.Select( a => a.Text ).ToArray() ); break;
				case "ui.more": more = true; break;
				case "command.reject": Refusal = args[0].Text; break;
				default: throw new Exception( "Unexpected profile operation: " + name );
			}
			return null;
		}

		public void Query( string key, bool self = false )
		{
			Rows.Clear(); Metrics.Clear(); Meter = ""; Score = -1;
			for ( var i = 0; i < 128; i += 8 )
			{
				more = false;
				host.Event( "ui.query", self ? host.Player : Staff, Text( key ), Int( i ) );
				if ( !more ) break;
			}
		}
	}

	public static void ProfileGuards( SBProgram program )
	{
		static void Check( bool ok, string message ) { if ( !ok ) throw new Exception( "Profile: " + message ); }
		var host = new TraceHost( program, new( "profile", _ => new( 0 ), HitDistance: 4096 ), new( 60, 42, Loss: 3 ), null );
		var view = host.profile = new ProfileTrace( host );
		host.Frame( 1, 1, new( double.NaN ) );
		view.Query( "history" );
		Check( view.Rows.Count == 0, "new player has flags" );
		host.Sample();
		host.Request( 1001 );
		host.Frame( 1.05, 1.05, new( 0 ) );
		host.Fire();
		view.Query( "history" );
		Check( view.Rows.Count == 3 && view.Rows[0][4] == "Combat" && view.Rows[0][5].Contains( "weapon=" + WeaponId )
			&& view.Rows[1][4] == "Network / Exploits" && view.Rows[1][2] == "Alerted" && view.Rows[2][4] == "Movement"
			&& view.Rows[2][2] == "Logged" && view.Rows[2][5].Contains( "nonfinite_samples=1" ) && view.Rows[2][5].Contains( "limit=" ), "detection metadata, grouping or actions" );
		view.Query( "risk" );
		Check( view.Score > 0 && view.Metrics["Ping"] == "42 ms" && view.Metrics["Packet Loss"] == "~3%" && view.Metrics["Server Tickrate"] == "60 Hz", "live score or connection values" );
		var score = view.Score;
		host.Command( "acexempt" );
		host.Frame( 2.25, 2.25, new( double.NaN ) );
		host.Sample(); host.Request( 1001 );
		view.Query( "risk" );
		Check( host.Findings.Count == 3 && view.Meter == "Exempt" && view.Rows.Single()[1].Contains( "4m 59s remaining · by Staff" ), "pause, attribution or countdown" );
		Check( view.Score > 0 && view.Score < score, "exempt score should still decay" );
		score = view.Score;
		host.Command( "acrevoke" );
		view.Query( "risk" );
		Check( view.Meter != "Exempt" && view.Score == score && view.Rows.Single()[1] == "", "revoke changed VL or left a banner" );
		host.AlertsEnabled = false;
		host.Request( 1001 );
		view.Query( "history" );
		Check( view.Rows.Count == 4 && view.Rows[0][2] == "Logged", "revoke did not resume or disabled alerts were claimed" );
		host.Command( "acreset" );
		view.Query( "risk" );
		Check( view.Meter == "Clean" && view.Score == 0 && view.Latest["actor"] == Staff.Text && view.Latest["detail:action"] == "Reset", "reset score or audit" );
		host.ExemptionHook( "arena@1.0.0" );
		view.Query( "risk" );
		Check( view.Rows.Single()[1].Contains( "Movement checks paused" ) && view.Rows[0][1].Contains( "arena@1.0.0" ), "hook scope or attribution" );
		host.Frame( 8, 8, new( 0 ) );
		view.Query( "risk", self: true );
		Check( view.Meter == "Clean" && view.Rows.Single()[8] == "none", "expired exemption or self actions" );
		for ( int i = 0; i < 9; i++ ) view.Record( "event" + i, "custom", "check_name=custom category=addon vl_added=1.25" );
		view.Latest["status"] = "confirmed_kick";
		view.Query( "history" );
		Check( view.Rows.Count == 13 && view.Rows[0][1] == "+1.25 VL" && view.Rows[0][2] == "Kicked" && view.Rows[0][4] == "Custom / Other", "pagination, custom group, review or staff actions counted as flags" );
		// Only a corroborating volley after an accepted staff alert may be marked as blocked.
		host.EnableVeto();
		host.AlertsEnabled = true;
		host.settings["medium"] = Number( 1 );
		host.settings["high"] = Number( 2 );
		host.Frame( 8.05, 8.05, new( 0 ) );
		host.Fire();
		host.Frame( 8.45, 8.45, new( 0 ) );
		host.Frame( 8.5, 8.5, new( 0 ) );
		host.Fire();
		view.Query( "history" );
		Check( host.Cancellations == 1 && view.Rows[0][2] == "Blocked" && view.Rows[1][2] == "Alerted", "combat veto or action precedence" );
		view.Query( "risk" );
		Check( view.Meter == "High Risk", "live thresholds did not update" );
		foreach ( var name in new[] { "acreset", "acexempt", "acrevoke", "accorrect", "ackick", "acban" } )
		{
			view.Refusal = "";
			SBValue[] args = name switch { "ackick" => [Staff, Text( "review" )], "acban" => [Staff, new( "duration", "1h" ), Text( "review" )], _ => [Staff] };
			host.Run( program.Commands.Single( c => c.Name == name ), args );
			Check( view.Refusal != "", "accepted self-target: " + name );
		}
		Console.WriteLine( $"Anticheat profile: live risk, categories, snapshots, review, pagination, blocked hits, exemptions, reset and self-target guards passed (peak {host.MaxCalls} calls)." );
	}
}
