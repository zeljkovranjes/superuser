/// <summary>One set of columns keeps actors, targets and times aligned when switching between individual logs and All.</summary>
public static class SuperuserLogsRows
{
	public const int ActorColumn = 1;
	public const int ActionColumn = 2;
	public const int TargetColumn = 3;
	public const int DetailsColumn = 4;
	public const int ToolsColumn = 5;
	public const int OutcomeColumn = 6;
	const int Cells = OutcomeColumn + 1;

	public static void Columns( SuperuserTable table )
	{
		table.AddColumn( SuperuserLocale.Text( "Time" ), 0f, false, false );
		table.HeaderCell( 0 ).Tooltip = SuperuserLocale.Text( "Time (UTC)" );
		table.AddPlayerColumn( SuperuserLocale.Text( "Actor" ), 0f, false );
		System.Action<SuperuserTableRowView> action = view => { ActionCell( view ); };
		table.AddCustomColumn( SuperuserLocale.Text( "Action" ), 0f, action );
		table.AddPlayerColumn( SuperuserLocale.Text( "Target" ), 0f, false );
		System.Action<SuperuserTableRowView> details = view => { DetailsCell( view ); };
		table.AddCustomColumn( SuperuserLocale.Text( "Details" ), 0f, details );
		System.Action<SuperuserTableRowView> slot = view => { view.AddCustomCell( new Sandbox.UI.Panel(), null ); };
		table.AddCustomColumn( "", 0f, slot );
		table.AddOutcomeColumn( 0f );
		table.HeaderCell( ActorColumn ).AddChild( new SuperuserLogsGrip( table, ActorColumn ) );
		table.HeaderCell( TargetColumn ).AddChild( new SuperuserLogsGrip( table, TargetColumn ) );
		table.Loading( true );
	}

	public static void People( SuperuserTableRowView view, SuperuserLogLine entry )
	{
		Rank( view.GetChild( ActorColumn, false ), entry.ActorRank );
		var target = view.GetChild( TargetColumn, false );
		var player = entry.TargetSteamId != "";
		target.SetClass( "no-player", !player );
		Rank( target, player ? entry.TargetRank : "" );
	}

	static void Rank( Sandbox.UI.Panel cell, string text )
	{
		cell.SetClass( "ranked", text != "" );
		var label = cell.GetChild( 2, false ) as Sandbox.UI.Label;
		if ( label is null )
		{
			if ( text == "" ) return;
			label = SuperuserText.Clip( cell.AddChild( new Sandbox.UI.Label( "", "logs-rank" ) ) );
			label.Tokenize = false;
		}
		label.SetClass( "hidden", text == "" );
		if ( label.Text != text ) label.Text = text;
	}

	static void ActionCell( SuperuserTableRowView view )
	{
		var cell = new Sandbox.UI.Panel();
		cell.AddClass( "logs-action-cell" );
		System.Action filter = () =>
		{
			var activate = view.CellAction;
			if ( activate is not null ) activate();
		};
		var data = SuperuserMenuSections.Data( view );
		var button = SuperuserTagPill.Add( cell, "", "", filter );
		System.Action<SuperuserTableRow> bind = row =>
		{
			if ( row is null ) return;
			var severity = row.ToneAt( 0 );
			view.SetClass( "logs-critical", severity == "critical" );
			view.SetClass( "logs-flag", severity == "flag" );
			SuperuserTagPill.Set( button, row.CellAt( ActionColumn ), row.ToneAt( ActionColumn ) );
			var tip = row.TipAt( ActionColumn );
			if ( tip == "" && row.Key.StartsWith( "audit:" ) )
			{
				if ( !string.IsNullOrEmpty( data.CommandInfo( button.Text ).Module ) )
				{
					var title = SuperuserMenuCommandPages.GroupTitle( data, button.Text );
					if ( !string.Equals( title, button.Text, System.StringComparison.OrdinalIgnoreCase ) )
						tip = SuperuserLocale.Text( "Module" ) + ": " + title;
				}
			}
			if ( (button.Tooltip ?? "") != tip ) button.Tooltip = tip;
		};
		view.AddCustomCell( cell, bind );
	}

	static void DetailsCell( SuperuserTableRowView view )
	{
		var details = new SuperuserLogsDetails();
		System.Action<SuperuserTableRow> bind = row =>
		{
			if ( row is null ) details.Bind( "", false );
			else details.Bind( row.CellAt( DetailsColumn ), row.ToneAt( DetailsColumn ) == "setting" );
		};
		view.AddCustomCell( details, bind );
	}

	public static SuperuserTableRow NewRow()
	{
		var row = new SuperuserTableRow();
		for ( int c = 0; c < Cells; c++ )
		{
			row.Cells.Add( "" );
			row.SteamIds.Add( "" );
			row.Tones.Add( "" );
			row.Tips.Add( "" );
		}
		return row;
	}

	public static bool IsSetting( SuperuserLogLine entry ) =>
		entry.Kind == "audit" && entry.Outcome == "success" && (entry.Command == "set" || entry.Command == "reset");

	public static string Details( SuperuserLogLine entry )
	{
		if ( entry.Text == "" ) return entry.Message;
		if ( entry.Message == "" || entry.Message == entry.Text ) return entry.Text;
		return entry.Text + ": " + entry.Message;
	}

	public static void Fill( SuperuserTableRow row, SuperuserLogLine entry, string kind )
	{
		// Id is unique within a stream, not across streams.
		row.Key = kind + ":" + entry.Id;
		Set( row, 0, SuperuserLogsTime.Clock( entry.AtTicks ), "", Severity( entry, kind ), SuperuserLogsTime.Exact( entry.AtTicks ) );
		Set( row, ActorColumn, Actor( entry ), entry.ActorSteamId, "", "" );
		var player = entry.TargetSteamId != "";
		var command = HasCommand( kind );
		Set( row, TargetColumn, player ? Target( entry ) : "", entry.TargetSteamId, "", "" );
		var screenshot = command && (entry.Command == "screenshot" || entry.Command == "screenshots");
		Set( row, ActionColumn, ActionTitle( kind, entry.Command ), "", Category( kind, entry.Command ), screenshot ? SuperuserLocale.Text( "Double-click row to open screenshot" ) : "" );
		if ( !command )
		{
			var what = !player && entry.TargetName != "" ? entry.Text + ": " + entry.TargetName : entry.Text;
			Set( row, DetailsColumn, what, "", "", "" );
			Set( row, OutcomeColumn, "", "", "", "" );
			return;
		}
		var origin = entry.Origin == "" ? "" : "[" + entry.Origin + "] ";
		var details = Details( entry );
		if ( !player && entry.TargetName != "" && !details.Contains( entry.TargetName ) )
			details = entry.TargetName + (details == "" ? "" : ": " + details);
		Set( row, DetailsColumn, origin + details, "", IsSetting( entry ) ? "setting" : "", "" );
		var outcome = SuperuserLogsOutcome.Word( entry.Outcome );
		if ( kind == "anticheat" )
		{
			var review = Review( entry );
			Set( row, OutcomeColumn, ReviewTitle( entry.Review ), "", ReviewTone( entry.Review ), outcome + ": " + entry.Message + "\n" + review );
		}
		else
		{
			Set( row, OutcomeColumn, outcome, "", SuperuserLogsOutcome.Tone( entry.Outcome ), SuperuserLogsOutcome.Tip( entry.Outcome ) );
		}
	}

	// Never infer severity from player-authored text. A manual clip is not a detection.
	static string Severity( SuperuserLogLine entry, string kind )
	{
		var flag = kind == "anticheat";
		if ( flag && (entry.Command == "clip" || entry.Review == "falsepositive") ) return "";
		if ( !flag && kind != "audit" ) return "";
		if ( entry.Command == "ban" || entry.Command == "banip" || entry.Command == "exploit" || (flag && entry.Message == "Ban") ) return "critical";
		return flag ? "flag" : "";
	}

	public static bool HasCommand( string kind ) => kind == "audit" || kind == "anticheat" || kind == "network";

	public static string ActionTitle( string kind, string command ) => HasCommand( kind ) ? command : KindTitle( kind );

	public static string Category( string kind, string command )
	{
		if ( kind == "anticheat" ) return "moderation";
		if ( kind != "audit" && kind != "network" ) return "";
		switch ( command )
		{
			case "grant": case "revoke": case "rank": case "rankof": case "testrank": case "group": case "user": case "claim": case "explain":
				return "permissions";
			case "kick": case "ban": case "banip": case "unban": case "gag": case "ungag": case "warn": case "unwarn":
			case "note": case "unnote": case "flag": case "exploit": case "punish": case "amend": case "rollback": case "evasion":
			case "screenshot": case "screenshots": case "report": case "reports":
			case "acclip": case "acreview": case "acforgive": case "acweapon":
				return "moderation";
			case "set": case "reset": case "preset": case "module": case "modules": case "area": case "storage": case "audit":
				return "config";
		}
		return command.StartsWith( "set " ) ? "config" : "";
	}

	static void Set( SuperuserTableRow row, int column, string text, string steamId, string tone, string tip )
	{
		row.Cells[column] = text;
		row.SteamIds[column] = steamId;
		row.Tones[column] = tone;
		row.Tips[column] = tip;
	}

	public static string Actor( SuperuserLogLine entry )
		=> entry.ActorName != "" ? entry.ActorName : entry.ActorSteamId != "" ? SuperuserLocale.Text( "Unknown player" ) : SuperuserLocale.Text( "Server" );

	public static string Target( SuperuserLogLine entry )
		=> entry.TargetName != "" ? entry.TargetName : entry.TargetSteamId != "" ? SuperuserLocale.Text( "Unknown player" ) : "";

	public static string ReviewTone( string state ) => state == "reviewed" ? "ok" : state == "falsepositive" ? "info" : "warn";

	public static string ReviewTitle( string state )
	{
		if ( state == "reviewed" ) return SuperuserLocale.Text( "Reviewed" );
		if ( state == "falsepositive" ) return SuperuserLocale.Text( "False positive" );
		return SuperuserLocale.Text( "Unreviewed" );
	}

	public static string Review( SuperuserLogLine entry )
	{
		var text = ReviewTitle( entry.Review );
		if ( entry.Reviewer != "" ) text += " / " + entry.Reviewer;
		if ( entry.Note != "" ) text += ": " + entry.Note;
		return text;
	}

	public static string KindTitle( string kind )
	{
		switch ( kind )
		{
			case "all": return SuperuserLocale.Text( "All" );
			case "audit": return SuperuserLocale.Text( "Audit" );
			case "network": return SuperuserLocale.Text( "Network" );
			case "anticheat": return SuperuserLocale.Text( "Anticheat" );
			case "connections": return SuperuserLocale.Text( "Connections" );
			case "chat": return SuperuserLocale.Text( "Chat" );
			case "kills": return SuperuserLocale.Text( "Kills" );
			case "damage": return SuperuserLocale.Text( "Damage" );
			case "pickups": return SuperuserLocale.Text( "Pickups" );
			case "respawns": return SuperuserLocale.Text( "Respawns" );
			case "spawns": return SuperuserLocale.Text( "Spawns" );
			case "performance": return SuperuserLocale.Text( "Performance" );
			case "tools": return SuperuserLocale.Text( "Tools" );
		}
		return kind;
	}
}
