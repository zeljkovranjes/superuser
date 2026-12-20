/// <summary>Controls for one pooled table slot. Event handlers always use the entry now in that slot.</summary>
public sealed class SuperuserLogsTools
{
	SuperuserLogsSection _logs;
	Sandbox.UI.Panel _origin;
	SuperuserTableRowView _view;
	SuperuserMenuLogEntry _entry;
	SuperuserIconButton _mark;
	SuperuserButton _group;
	Sandbox.UI.Panel _branch;
	SuperuserButton _around;
	SuperuserButton _clip;
	SuperuserButton _watch;
	SuperuserIconButton _review;
	string _clipPlayer;
	string _clipName;
	string _reviewState = "";
	string _reviewNote = "";
	string _reviewer = "";

	public SuperuserLogsTools( SuperuserLogsSection logs, Sandbox.UI.Panel origin, SuperuserTableRowView view )
	{
		_logs = logs;
		_origin = origin;
		_view = view;
		view.GetChild( SuperuserLogsRows.TargetColumn, false ).AddClass( "logs-target" );
		var actor = view.GetChild( 1, false );
		var name = actor.GetChild( 1, false );
		name.Parent = actor.AddChild<Sandbox.UI.Panel>( "logs-identity" );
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
		_group = left.AddChild( new SuperuserButton( "", "secondary", expand ) );
		_group.AddClass( "logs-repeat" );
		_branch = view.AddChild<Sandbox.UI.Panel>( "logs-branch hidden" );
		_branch.AddChild<Sandbox.UI.Panel>( "branch-stem" );
		_branch.AddChild<Sandbox.UI.Panel>( "branch-arm" );
		SuperuserIcons.Add( _branch, "chevron-right" );

		var right = view.AddChild<Sandbox.UI.Panel>( "logs-tools" );
		System.Action watch = Watch;
		_watch = right.AddChild( new SuperuserButton( SuperuserLocale.Text( "Watch Clip" ), "secondary", watch ) );
		_watch.AddClass( "logs-watch" );
		System.Action review = Review;
		_review = right.AddChild( new SuperuserIconButton( "flag", SuperuserLocale.Text( "Review flag" ), "", review ) );
		System.Action clip = Clip;
		_clip = right.AddChild( new SuperuserButton( SuperuserLocale.Text( "Clip" ), "ghost", clip ) );
		System.Action around = () => { _logs.Around( _entry.AtTicks ); };
		_around = right.AddChild( new SuperuserButton( "±30s", "ghost", around ) );
		_around.Tooltip = SuperuserLocale.Text( "Show all logs 30 seconds before and after this event" );
		System.Action copy = Copy;
		right.AddChild( new SuperuserIconButton( "copy", SuperuserLocale.Text( "Copy this entry" ), "", copy ) );
	}

	public void Bind( SuperuserMenuLogEntry entry, bool expanded, bool badge, bool canManage, bool canWatch )
	{
		_entry = entry;
		_view.GetChild( 1, false ).SetClass( "module-link", entry.Kind == "anticheat" && entry.ActorSteamId == "" && SuperuserLogDetail.CanOpenCheck( SuperuserMenuSections.Root( _origin ) ) );
		_view.GetChild( SuperuserLogsRows.TargetColumn, false ).SetClass( "icon-only", entry.TargetSteamId == "" && (entry.TargetName == "" || (entry.Kind != "audit" && entry.Kind != "anticheat")) );
		_reviewState = entry.Review;
		_reviewNote = entry.Note;
		_reviewer = entry.Reviewer;
		_around.SetClass( "hidden", entry.AtTicks <= 0 );
		_watch.SetClass( "hidden", !canWatch || entry.ClipId == "" );
		var review = canManage && entry.Kind == "anticheat";
		_review.SetClass( "hidden", !review );
		if ( review )
		{
			_review.SetIcon( entry.Review == "reviewed" ? "check" : entry.Review == "falsepositive" ? "strike" : "flag" );
			_review.Rename( SuperuserLocale.Text( "Review flag" ) + "\n" + SuperuserLogsRows.Review( entry ) );
		}
		_branch.SetClass( "hidden", entry.GroupIndex == 0 );
		_branch.SetClass( "last", entry.GroupIndex + 1 == entry.GroupCount );
		_branch.SetClass( "continuation", badge && entry.GroupIndex > 0 );
		_group.SetClass( "hidden", !badge );
		if ( badge )
		{
			_group.Text = "x" + entry.GroupCount;
			_group.SetClass( "expanded", expanded );
			var tip = SuperuserLocale.Text( expanded ? "Collapse repeated entries" : "Expand repeated entries" );
			if ( expanded && entry.GroupIndex > 0 ) tip += "\n" + (entry.GroupIndex + 1) + " / " + entry.GroupCount;
			_group.Tooltip = tip;
		}
		ClipAccess( canManage );
	}

	public void Clear()
	{
		if ( _entry is null ) return;
		_entry = null;
		// Pinned rows can reuse this slot without binding interactive tools.
		_view.SetClass( "logs-marked", false );
		_view.GetChild( 1, false ).SetClass( "module-link", false );
		_view.GetChild( SuperuserLogsRows.TargetColumn, false ).SetClass( "icon-only", false );
	}

	public bool ReviewChanged() => _entry is not null && (_reviewState != _entry.Review || _reviewNote != _entry.Note || _reviewer != _entry.Reviewer);

	public void Mark( bool selected, bool full )
	{
		_mark.Active = selected;
		_mark.SetEnabled( selected || !full, SuperuserLocale.Text( "Copy or clear your selection first" ) );
		_view.SetClass( "logs-marked", selected );
	}

	// Audit targets and flagged players are the subject, not the staff member who took the action.
	public static bool ClipTarget( SuperuserMenuLogEntry entry ) => entry.TargetSteamId != "" && (entry.Command != "" || entry.ActorSteamId == "");

	public void ClipAccess( bool canManage )
	{
		var target = ClipTarget( _entry );
		var id = target ? _entry.TargetSteamId : _entry.ActorSteamId;
		if ( !canManage || id == "" || !SuperuserLogActions.CanClip( _origin, id ) ) id = "";
		var name = target ? _entry.TargetName : _entry.ActorName;
		if ( _clipPlayer == id && _clipName == name ) return;
		_clip.SetClass( "hidden", id == "" );
		_clipPlayer = id;
		_clipName = name;
		if ( id == "" ) return;
		_clip.Tooltip = SuperuserLocale.Text( "Save the last 10 seconds for" ) + " " + (name == "" ? id : name);
	}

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
		var entries = new List<SuperuserMenuLogEntry> { _entry };
		SuperuserLogActions.Copy( _origin, entries );
	}

	void Clip()
	{
		if ( _clipPlayer != "" && SuperuserLogActions.CanClip( _origin, _clipPlayer ) ) SuperuserLogActions.Clip( _origin, _clipPlayer );
	}

	void Watch()
	{
		if ( _entry.ClipId != "" && SuperuserLogActions.CanWatch( _origin ) ) SuperuserLogReplay.Watch( _origin, _entry.ClipId );
	}

	void Review()
	{
		if ( _entry.Kind == "anticheat" && SuperuserLogActions.CanManage( _origin ) ) SuperuserLogActions.Review( _origin, _entry );
	}
}
