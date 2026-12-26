/// <summary>Compact view of a log row. It uses the full table's formatter, but needs no table or inspector of its own.</summary>
public sealed class SuperuserActivityRow : Sandbox.UI.Panel
{
	Sandbox.UI.Label _time;
	SuperuserAvatar _avatar;
	Sandbox.UI.Label _actor;
	SuperuserButton _action;
	Sandbox.UI.Label _detail;
	SuperuserChip _outcome;
	SuperuserTableRow _row = SuperuserLogsRows.NewRow();
	string _key;

	// Reopen the same scoped page, even when this entry is no longer in the global latest activity.
	public string Player { get; set; } = "";

	public SuperuserActivityRow()
	{
		AddClass( "activity-row" );
		System.Action open = Open;
		AddEventListener( "onclick", open );
		_time = AddChild( new Sandbox.UI.Label( "", "activity-time" ) );
		_avatar = AddChild( new SuperuserAvatar() );
		_actor = SuperuserText.Clip( AddChild( new Sandbox.UI.Label( "", "activity-actor" ) ) );
		_action = SuperuserTagPill.Add( this, "", "", open );
		_detail = SuperuserText.Clip( AddChild( new Sandbox.UI.Label( "", "activity-detail" ) ) );
		_outcome = SuperuserStatusBadge.Add( this, "", "" );
	}

	void Open()
	{
		if ( _key is not null ) SuperuserMenuSections.Go( this, "logs", (Player == "" ? "activity/" : "player/" + Player + "/") + _key );
	}

	void ShowRow( string key, string actor, string id, string text, string outcome, string tone )
	{
		_key = key;
		RemoveClass( "hidden" );
		SetClass( "interactive", key is not null );
		_actor.Text = actor;
		_avatar.SetClass( "hidden", string.IsNullOrEmpty( id ) );
		if ( !string.IsNullOrEmpty( id ) ) _avatar.Show( id );
		_detail.Text = text;
		_outcome.SetClass( "hidden", outcome == "" );
		_outcome.Set( outcome, tone );
	}

	public void Bind( SuperuserLogLine entry )
	{
		SuperuserLogsRows.Fill( _row, entry, entry.Kind );
		_time.Text = _row.CellAt( 0 );
		_time.Tooltip = _row.TipAt( 0 );
		_actor.Tooltip = _row.TipAt( 1 );
		_action.RemoveClass( "hidden" );
		SuperuserTagPill.Set( _action, _row.CellAt( SuperuserLogsRows.ActionColumn ), _row.ToneAt( SuperuserLogsRows.ActionColumn ) );
		_outcome.Tooltip = _row.TipAt( SuperuserLogsRows.OutcomeColumn );
		var details = _row.CellAt( SuperuserLogsRows.DetailsColumn );
		if ( details == "" ) details = _row.CellAt( SuperuserLogsRows.TargetColumn );
		ShowRow( _row.Key, _row.CellAt( SuperuserLogsRows.ActorColumn ), entry.ActorSteamId, details, _row.CellAt( SuperuserLogsRows.OutcomeColumn ), _row.ToneAt( SuperuserLogsRows.OutcomeColumn ) );
	}

	public void Brief( SuperuserMenuActivity entry, bool canOpen )
	{
		_time.Text = SuperuserLogsTime.Clock( entry.AtTicks );
		_time.Tooltip = SuperuserLogsTime.Exact( entry.AtTicks );
		_actor.Tooltip = entry.ActorSteamId;
		_action.AddClass( "hidden" );
		_outcome.Tooltip = "";
		var result = entry.Outcome == "ok" ? "success" : entry.Outcome;
		ShowRow( canOpen ? "" : null, entry.Actor, entry.ActorSteamId, entry.Text, result == "" ? "" : SuperuserLogsOutcome.Word( result ), SuperuserLogsOutcome.Tone( result ) );
	}
}
