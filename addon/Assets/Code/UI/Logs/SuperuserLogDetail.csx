/// <summary>One inspector follows the selected row. Only names resolved by this menu can become destinations.</summary>
public sealed class SuperuserLogDetail : Sandbox.UI.Panel
{
	SuperuserButton _source;
	Sandbox.UI.Label _title;
	SuperuserChip _result;
	Sandbox.UI.Label _time;
	Sandbox.UI.Label _actor;
	Sandbox.UI.Label _actorRank;
	Sandbox.UI.Label _actorId;
	Sandbox.UI.Label _target;
	Sandbox.UI.Label _targetRank;
	Sandbox.UI.Label _targetId;
	Sandbox.UI.Label _eventId;
	Sandbox.UI.Label _reason;
	SuperuserLogsDetails _setting;
	Sandbox.UI.Panel _staff;
	SuperuserChip _status;
	Sandbox.UI.Label _reviewer;
	Sandbox.UI.Label _note;
	SuperuserButton _watch;
	SuperuserButton _review;
	SuperuserButton _clip;
	SuperuserButton _archive;
	SuperuserButton _around;
	SuperuserLogLine _entry;
	string _clipPlayer;
	string _section;
	string _key;
	bool _reveal;

	public SuperuserLogDetail()
	{
		AddClass( "logs-detail superuser-scroll hidden" );
		var head = AddChild<Sandbox.UI.Panel>( "event-head" );
		System.Action open = Open;
		_source = head.AddChild( new SuperuserButton( "", "secondary", open ) );
		_source.AddClass( "event-source ui-compact" );
		_title = Label( head, "event-title" );
		_result = SuperuserStatusBadge.Add( head, "", "" );
		_time = Label( head, "event-time" );

		var actions = head.AddChild<Sandbox.UI.Panel>( "event-actions ui-compact-actions" );
		System.Action watch = Watch;
		_watch = actions.AddChild( new SuperuserButton( SuperuserLocale.Text( "Watch Clip" ), "secondary", watch ) );
		System.Action replay = () => { if ( _entry is not null ) SuperuserLogActions.Play( this, _entry.ArchiveCommand, _entry.ArchiveId ); };
		_archive = actions.AddChild( new SuperuserButton( SuperuserLocale.Text( "Watch Replay" ), "secondary", replay ) );
		System.Action clip = Clip;
		_clip = actions.AddChild( new SuperuserButton( SuperuserLocale.Text( "Clip" ), "ghost", clip ) );
		System.Action around = Around;
		_around = actions.AddChild( new SuperuserButton( "±30s", "ghost", around ) );
		_around.Tooltip = SuperuserLocale.Text( "Show all logs 30 seconds before and after this event" );
		System.Action copy = Copy;
		actions.AddChild( new SuperuserIconButton( "copy", SuperuserLocale.Text( "Copy this entry" ), "", copy ) );

		var people = AddChild<Sandbox.UI.Panel>( "event-people" );
		var actor = people.AddChild<Sandbox.UI.Panel>( "event-person" );
		Label( actor, "event-key" ).Text = SuperuserLocale.Text( "Actor" );
		_actor = Label( actor, "event-name" );
		_actorRank = Label( actor, "event-rank" );
		_actorId = Label( actor, "event-id" );
		var target = people.AddChild<Sandbox.UI.Panel>( "event-person" );
		Label( target, "event-key" ).Text = SuperuserLocale.Text( "Target" );
		_target = Label( target, "event-name" );
		_targetRank = Label( target, "event-rank" );
		_targetId = Label( target, "event-id" );
		_eventId = Label( people, "event-id event-record" );
		_reason = Label( this, "event-text" );
		_setting = AddChild( new SuperuserLogsDetails() );
		_setting.AddClass( "event-setting hidden" );

		_staff = AddChild<Sandbox.UI.Panel>( "event-staff ui-compact-actions" );
		_status = SuperuserStatusBadge.Add( _staff, "", "" );
		_reviewer = Label( _staff, "event-reviewer" );
		System.Action review = Review;
		_review = _staff.AddChild( new SuperuserButton( SuperuserLocale.Text( "Review flag" ), "secondary", review ) );
		_note = Label( this, "event-text event-note" );
	}

	static Sandbox.UI.Label Label( Sandbox.UI.Panel parent, string classes )
	{
		var label = parent.AddChild( new Sandbox.UI.Label( "" ) );
		label.AddClass( classes );
		return label;
	}

	static void Person( Sandbox.UI.Label name, Sandbox.UI.Label rank, Sandbox.UI.Label id, string display, string title, string steamId )
	{
		name.Parent.SetClass( "hidden", display == "" && steamId == "" );
		name.Text = display;
		name.SetClass( "hidden", display == steamId );
		rank.SetClass( "hidden", title == "" );
		rank.Text = title;
		rank.Tooltip = title == "" ? "" : SuperuserLocale.Text( "Current rank" );
		id.Text = steamId;
		id.SetClass( "hidden", steamId == "" );
	}

	public override void Tick()
	{
		base.Tick();
		if ( !_reveal || !IsVisible || Box.Rect.Height <= 0 ) return;
		Parent.ScrollIntoView( Box.Rect );
		_reveal = false;
	}

	public void Show( SuperuserLogLine entry )
	{
		SetClass( "hidden", entry is null );
		if ( entry is null ) { _entry = null; return; }
		if ( _entry is null || _entry.Kind != entry.Kind || _entry.Id != entry.Id )
		{
			ScrollOffset = Vector2.Zero;
			_reveal = true;
		}
		_entry = entry;
		var flag = entry.Kind == "anticheat";
		var command = SuperuserLogsRows.HasCommand( entry.Kind );
		var name = Source( entry );
		_source.SetClass( "hidden", name == "" );
		_source.Text = name;
		_source.Tooltip = SuperuserLocale.Text( "Open settings" );
		_title.Text = SuperuserLogsRows.ActionTitle( entry.Kind, entry.Command );
		_title.SetClass( "event-command", command );
		_time.Text = SuperuserLogsTime.Exact( entry.AtTicks );
		_eventId.Text = SuperuserLocale.Text( "ID" ) + " " + entry.Id;
		_eventId.SetClass( "hidden", entry.Id == "" );
		_result.SetClass( "hidden", !command );
		if ( command )
		{
			_result.Set( SuperuserLogsOutcome.Word( entry.Outcome ), SuperuserLogsOutcome.Tone( entry.Outcome ) );
			_result.Tooltip = flag ? entry.Message : SuperuserLogsOutcome.Tip( entry.Outcome );
		}
		_watch.SetClass( "hidden", entry.ClipId == "" || !SuperuserLogActions.CanWatch( this ) );
		_archive.SetClass( "hidden", entry.ArchiveId == "" || SuperuserLogActions.Playback( this, entry.ArchiveCommand ) is null );
		_around.SetClass( "hidden", entry.AtTicks <= 0 );
		var clipTarget = SuperuserLogsTools.ClipTarget( entry );
		_clipPlayer = clipTarget ? entry.TargetSteamId : entry.ActorSteamId;
		ClipAccess();
		if ( _clipPlayer != "" )
		{
			var clipName = clipTarget ? entry.TargetName : entry.ActorName;
			_clip.Tooltip = SuperuserLocale.Text( "Save the last 10 seconds for" ) + " " + (clipName == "" ? _clipPlayer : clipName);
		}

		var actor = SuperuserLogsRows.Actor( entry );
		Person( _actor, _actorRank, _actorId, actor == name && entry.ActorSteamId == "" ? "" : actor, entry.ActorRank, entry.ActorSteamId );
		Person( _target, _targetRank, _targetId, entry.TargetSteamId == "" ? "" : SuperuserLogsRows.Target( entry ), entry.TargetRank, entry.TargetSteamId );
		var details = SuperuserLogsRows.Details( entry );
		if ( command && entry.Outcome == "" ) details += " " + SuperuserLogsOutcome.Tip( entry.Outcome );
		var setting = SuperuserLogsRows.IsSetting( entry );
		if ( setting ) _setting.Bind( details, true );
		var formatted = setting && _setting.Structured;
		_setting.SetClass( "hidden", !formatted );
		if ( entry.TargetSteamId == "" && entry.TargetName != "" && !details.Contains( entry.TargetName ) ) details = entry.TargetName + (details == "" ? "" : ": " + details);
		if ( entry.Origin != "" ) details = "[" + entry.Origin + "] " + details;
		_reason.Text = details;
		_reason.SetClass( "hidden", formatted || details == "" );
		// CAnticheat embeds VL in the reason, not a separate numeric field.
		_reason.SetClass( "event-evidence", flag );

		_staff.SetClass( "hidden", !flag );
		_note.SetClass( "hidden", !flag || entry.Note == "" );
		if ( !flag ) return;
		_status.Set( SuperuserLogsRows.ReviewTitle( entry.Review ), SuperuserLogsRows.ReviewTone( entry.Review ) );
		_review.SetClass( "hidden", !SuperuserLogActions.CanManage( this ) );
		_reviewer.SetClass( "hidden", entry.Reviewer == "" );
		if ( entry.Reviewer != "" ) _reviewer.Text = SuperuserLocale.Text( "Last reviewed by" ) + " " + entry.Reviewer;
		if ( entry.Note != "" ) _note.Text = SuperuserLocale.Text( "Note" ) + ": " + entry.Note;
	}

	public void ClipAccess()
	{
		if ( _entry is not null ) _clip.SetClass( "hidden", _clipPlayer == "" || !SuperuserLogActions.CanClip( this, _clipPlayer ) );
	}

	void Clip()
	{
		if ( _entry is not null && _clipPlayer != "" ) SuperuserLogActions.Clip( this, _clipPlayer );
	}

	void Watch()
	{
		if ( _entry is not null && _entry.ClipId != "" && SuperuserLogActions.CanWatch( this ) ) SuperuserLogReplay.Watch( this, _entry.ClipId );
	}

	void Review()
	{
		if ( _entry is not null ) SuperuserLogActions.Review( this, _entry );
	}

	void Copy()
	{
		if ( _entry is not null ) SuperuserLogActions.Copy( this, new List<SuperuserLogLine> { _entry } );
	}

	void Around()
	{
		var root = SuperuserMenuSections.Root( this );
		if ( root is null || _entry is null || _entry.AtTicks <= 0 ) return;
		foreach ( var slot in root.Slots )
		{
			if ( slot.Allowed && slot.Section is SuperuserLogsSection logs )
			{
				logs.Around( _entry.AtTicks );
				return;
			}
		}
	}

	string Source( SuperuserLogLine entry )
	{
		_section = "";
		_key = "";
		var root = SuperuserMenuSections.Root( this );
		if ( root is null ) return "";
		var data = root.Data;
		if ( entry.Kind == "anticheat" )
		{
			if ( !CanOpenCheck( root ) ) return "";
			_section = "canticheat";
			_key = Check( data, entry );
			return "CAnticheat";
		}
		if ( entry.Kind != "audit" ) return "";
		var module = data.CommandInfo( entry.Command ).Module;
		if ( entry.Command == "set" || entry.Command == "reset" )
		{
			var args = SuperuserTokenizer.Tokenize( entry.Text );
			if ( args.Tokens.Count == 0 ) return "";
			var setting = SuperuserModulesDetail.Setting( data.Settings(), args.Tokens[0] );
			if ( setting is null ) return "";
			if ( setting.Section == "settings" && root.Allowed( "settings" ) )
			{
				_section = "settings";
				_key = setting.Key;
				return SuperuserLocale.Text( setting.Group == "" ? "Settings" : setting.Group );
			}
			module = setting.Section;
			_key = ":setting:" + setting.Key;
		}
		if ( module == "" || !root.Allowed( "modules" ) ) return "";
		var info = SuperuserModulesRules.Find( data, module );
		if ( info is null ) return "";
		_section = "modules";
		if ( _key == "" ) _key = module;
		return info.Title == "" ? module : info.Title;
	}

	public static bool CanOpenCheck( SuperuserMenuRoot root ) => root is not null && root.Allowed( "canticheat" ) && root.Data.Has( SuperuserPermissions.AuditRead ) && root.Data.Has( "canticheat.view" );

	// A manual clip has no check. A retired check must not produce a dead settings window.
	public static string Check( SuperuserMenuData data, SuperuserLogLine entry )
	{
		if ( entry.Command == "clip" ) return ":options";
		return SuperuserModulesDetail.Setting( data.Settings(), "canticheat." + entry.Command + ".on" ) is null ? "" : entry.Command;
	}

	void Open()
	{
		var root = SuperuserMenuSections.Root( this );
		if ( root is not null && root.Allowed( _section ) ) root.Go( _section, _key );
	}
}
