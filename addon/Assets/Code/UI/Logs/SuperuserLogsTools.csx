/// <summary>Controls for one pooled table slot. Event handlers always use the entry now in that slot.</summary>
public sealed class SuperuserLogsTools
{
	SuperuserLogsSection _logs;
	Sandbox.UI.Panel _origin;
	SuperuserTableRowView _view;
	SuperuserLogLine _entry;
	SuperuserIconButton _mark;
	SuperuserButton _group;
	Sandbox.UI.Panel _branch;
	SuperuserIconButton _more;
	string _reviewState = "";
	string _reviewNote = "";
	string _reviewer = "";

	public SuperuserLogsTools( SuperuserLogsSection logs, Sandbox.UI.Panel origin, SuperuserTableRowView view )
	{
		_logs = logs;
		_origin = origin;
		_view = view;
		System.Action<int> player = Player;
		view.PlayerMenu = player;
		System.Action filter = () => { if ( _entry is not null ) _logs.ActionFilter( _entry ); };
		view.CellAction = filter;
		System.Action<bool> select = Select;
		view.ModifiedClick = select;
		var left = view.AddChild<Sandbox.UI.Panel>( "logs-pick" );
		System.Action mark = () => { Select( false ); };
		_mark = left.AddChild( new SuperuserIconButton( "check", SuperuserLocale.Text( "Select for copying. Ctrl-click to toggle, Shift-click for a range." ), "", mark ) );
		System.Action expand = () => { _logs.Expand( _entry ); };
		var repeat = left.AddChild<Sandbox.UI.Panel>( "logs-group" );
		_group = repeat.AddChild( new SuperuserButton( "", "secondary", expand ) );
		_group.AddClass( "logs-repeat ui-compact" );
		_branch = repeat.AddChild<Sandbox.UI.Panel>( "logs-branch hidden" );
		_branch.AddChild<Sandbox.UI.Panel>( "branch-stem" );
		_branch.AddChild<Sandbox.UI.Panel>( "branch-arm" );
		SuperuserIcons.Add( _branch, "chevron-right" );

		var right = view.GetChild( SuperuserLogsRows.ToolsColumn, false );
		right.AddClass( "logs-tools ui-compact-actions" );
		System.Action copy = Copy;
		right.AddChild( new SuperuserIconButton( "copy", SuperuserLocale.Text( "Copy this entry" ), "", copy ) );
		System.Action more = More;
		_more = right.AddChild( new SuperuserIconButton( "more", SuperuserLocale.Text( "More" ), "", more ) );
	}

	public void Bind( SuperuserLogLine entry, bool expanded, bool badge, bool canManage, bool canWatch )
	{
		_entry = entry;
		_view.GetChild( 1, false ).SetClass( "module-link", entry.Kind == "anticheat" && entry.ActorSteamId == "" && SuperuserLogDetail.CanOpenCheck( SuperuserMenuSections.Root( _origin ) ) );
		_reviewState = entry.Review;
		_reviewNote = entry.Note;
		_reviewer = entry.Reviewer;
		_more.SetClass( "hidden", entry.AtTicks <= 0 && !(canWatch && entry.ClipId != "") && !(canManage && (entry.Kind == "anticheat" || SuperuserLogActions.CanClip( _origin, ClipPlayer( entry ) ))) );
		_branch.SetClass( "hidden", entry.GroupIndex == 0 || badge );
		_branch.SetClass( "last", entry.GroupIndex + 1 == entry.GroupCount );
		_group.SetClass( "hidden", !badge );
		if ( badge )
		{
			_group.Text = "x" + entry.GroupCount;
			_group.SetClass( "expanded", expanded );
			var tip = SuperuserLocale.Text( expanded ? "Collapse repeated entries" : "Expand repeated entries" );
			if ( expanded && entry.GroupIndex > 0 ) tip += "\n" + (entry.GroupIndex + 1) + " / " + entry.GroupCount;
			_group.Tooltip = tip;
		}
	}

	public void Clear()
	{
		if ( _entry is null ) return;
		_entry = null;
		// Pinned rows can reuse this slot without binding interactive tools.
		_view.SetClass( "logs-marked", false );
		_view.GetChild( 1, false ).SetClass( "module-link", false );
	}

	public bool ReviewChanged() => _entry is not null && (_reviewState != _entry.Review || _reviewNote != _entry.Note || _reviewer != _entry.Reviewer);

	public void Mark( bool selected, bool full )
	{
		_mark.Active = selected;
		_mark.SetEnabled( selected || !full, SuperuserLocale.Text( "Copy or clear your selection first" ) );
		_view.SetClass( "logs-marked", selected );
	}

	// Audit targets and flagged players are the subject, not the staff member who took the action.
	public static bool ClipTarget( SuperuserLogLine entry ) => entry.TargetSteamId != "" && (entry.Command != "" || entry.ActorSteamId == "");

	static string ClipPlayer( SuperuserLogLine entry ) => ClipTarget( entry ) ? entry.TargetSteamId : entry.ActorSteamId;

	void Select( bool range ) => _logs.Pick( _view.Key, range );

	void Player( int column )
	{
		var target = column == SuperuserLogsRows.TargetColumn;
		var id = target ? _entry.TargetSteamId : _entry.ActorSteamId;
		if ( id == "" )
		{
			var root = SuperuserMenuSections.Root( _origin );
			if ( !target && _entry.Kind == "anticheat" && SuperuserLogDetail.CanOpenCheck( root ) )
				root.Go( "canticheat", SuperuserLogDetail.Check( root.Data, _entry ) );
			return;
		}
		System.Action<string> filter = _logs.FilterPlayer;
		SuperuserLogActions.Player( _origin, id, target ? _entry.TargetName : _entry.ActorName, filter );
	}

	void Copy()
	{
		var entries = new List<SuperuserLogLine> { _entry };
		SuperuserLogActions.Copy( _origin, entries );
	}

	// Keep the clicked event even if a live refresh reuses this row while the menu is open.
	void More()
	{
		var entry = _entry;
		var menu = SuperuserContextMenu.OpenAt( _origin, Mouse.Position );
		if ( entry.AtTicks > 0 )
		{
			System.Action around = () => { _logs.Around( entry.AtTicks ); };
			menu.Add( "timer", "±30s", "", true, "", around ).Tooltip = SuperuserLocale.Text( "Show all logs 30 seconds before and after this event" );
		}
		var id = ClipPlayer( entry );
		if ( SuperuserLogActions.CanClip( _origin, id ) )
		{
			System.Action clip = () => { SuperuserLogActions.Clip( _origin, id ); };
			menu.Add( "save", SuperuserLocale.Text( "Clip" ), "", true, "", clip );
		}
		if ( entry.ClipId != "" && SuperuserLogActions.CanWatch( _origin ) )
		{
			System.Action watch = () => { if ( SuperuserLogActions.CanWatch( _origin ) ) SuperuserLogReplay.Watch( _origin, entry.ClipId ); };
			menu.Add( "eye", SuperuserLocale.Text( "Watch Clip" ), "", true, "", watch );
		}
		if ( entry.Kind == "anticheat" && SuperuserLogActions.CanManage( _origin ) )
		{
			System.Action review = () => { SuperuserLogActions.Review( _origin, entry ); };
			menu.Add( "flag", SuperuserLocale.Text( "Review flag" ), "", true, "", review );
		}
	}
}
