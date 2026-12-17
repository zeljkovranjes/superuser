/// <summary>
/// One row of CAnticheat's weapons window (<see cref="CAnticheatWeaponsPanel"/>), kept and reused: a pack (its count,
/// where it comes from, its choice; a click on its name opens it) or a weapon under its pack (its picture when the
/// game has one, when a player last held it, what decides it, its state). Each has the three states to pick from and
/// a reset to default when it has a choice of its own.
/// </summary>
public sealed class CAnticheatWeaponRow : Sandbox.UI.Panel
{
	CAnticheatWeaponsPanel _panel;
	Sandbox.UI.Panel _thumb;
	Sandbox.UI.IconPanel _icon;
	Sandbox.UI.Panel _words;
	Sandbox.UI.Label _title;
	Sandbox.UI.Label _detail;
	Sandbox.UI.Label _mark;
	SuperuserSegmented _states;
	SuperuserIconButton _reset;
	SuperuserIconButton _open;
	string _picture = "";
	Task _load;

	/// <summary>"pack", "weapon", or "" while it shows nothing.</summary>
	public string RowType { get; private set; } = "";

	/// <summary>The pack's id or the weapon's key.</summary>
	public string RowKey { get; private set; } = "";

	public string RowName { get; private set; } = "";

	public string RowChoice { get; private set; } = "";

	/// <summary>Whether its picture is still loading.</summary>
	public bool Loading => _load is not null && !_load.IsCompleted;

	public CAnticheatWeaponRow( CAnticheatWeaponsPanel panel )
	{
		_panel = panel;
		AddClass( "ac-weapon-row hidden" );
		_thumb = AddChild<Sandbox.UI.Panel>( "ac-weapon-thumb" );
		_icon = _thumb.AddChild( new Sandbox.UI.IconPanel( "target" ) );
		_words = AddChild<Sandbox.UI.Panel>( "ac-weapon-words" );
		_title = SuperuserText.Clip( _words.AddChild( new Sandbox.UI.Label( "" ) ) );
		_title.AddClass( "ac-weapon-title" );
		_detail = SuperuserText.Clip( _words.AddChild( new Sandbox.UI.Label( "" ) ) );
		_detail.AddClass( "ac-weapon-detail" );
		System.Action open = () => { if ( RowType == "pack" ) _panel.OpenPack( RowKey ); };
		_words.AddEventListener( "onclick", open );
		_mark = AddChild( new Sandbox.UI.Label( "" ) );
		_mark.AddClass( "ac-weapon-mark" );
		_states = AddChild( new SuperuserSegmented() );
		_states.AddClass( "ac-weapon-states" );
		_states.Add( CAnticheatWeapons.Full, SuperuserLocale.Text( "Full" ), "", SuperuserLocale.Text( "Full checks: every shot check looks at it, statistics too." ) );
		_states.Add( CAnticheatWeapons.Basic, SuperuserLocale.Text( "Basic" ), "", SuperuserLocale.Text( "Basic checks: rule checks only, no statistics." ) );
		_states.Add( CAnticheatWeapons.Ignored, SuperuserLocale.Text( "Ignored" ), "", SuperuserLocale.Text( "No shot check looks at it." ) );
		_states.Add( CAnticheatWeapons.Banned, SuperuserLocale.Text( "Banned" ), "", SuperuserLocale.Text( "Not allowed on this server: it can't be spawned or given, is taken from players' hands, and its hits do nothing (players exempt from CAnticheat keep it)." ) );
		System.Action<string> picked = state => { _panel.Choose( RowType == "pack", RowKey, RowName, state ); };
		_states.Changed = picked;
		System.Action reset = () => { _panel.Choose( RowType == "pack", RowKey, RowName, "default" ); };
		_reset = AddChild( new SuperuserIconButton( "reset", SuperuserLocale.Text( "Back to default" ), "", reset ) );
		_reset.AddClass( "ac-weapon-reset" );
		_open = AddChild( new SuperuserIconButton( "chevron-right", SuperuserLocale.Text( "Show its weapons" ), "", open ) );
		_open.AddClass( "ac-weapon-open" );
	}

	/// <summary>Shows a row of the host's page (null hides it); <paramref name="canChange"/>: the viewer may change choices.</summary>
	public void Show( JsonObject item, bool opened, bool canChange )
	{
		RowType = CAnticheatUi.Text( item, "type" );
		SetClass( "hidden", item is null || RowType == "" );
		SetClass( "gap", RowType == "gap" );
		SetClass( "pack", RowType == "pack" );
		SetClass( "weapon", RowType == "weapon" );
		if ( RowType != "pack" && RowType != "weapon" )
		{
			RowType = "";
			return;
		}

		if ( RowType == "pack" ) ShowPack( item, opened );
		else ShowWeapon( item );
		_states.SetClass( "locked", !canChange );
		_states.Tooltip = !canChange ? SuperuserLocale.Text( "Changing weapons needs admin.settings.edit." ) : "";
		_reset.SetClass( "hidden", RowChoice == "" || !canChange );
	}

	void ShowPack( JsonObject item, bool opened )
	{
		RowKey = CAnticheatUi.Text( item, "id" );
		RowName = CAnticheatUi.Text( item, "title" );
		RowChoice = CAnticheatUi.Text( item, "choice" );
		var kind = CAnticheatUi.Text( item, "kind" );
		_title.Text = RowName;
		_title.Tooltip = RowKey;
		_detail.Text = PackDetail( item );
		_mark.Text = SuperuserLocale.Text( KindWords( kind ) );
		_mark.Tooltip = kind == "name" ? SuperuserLocale.Text( "The game doesn't say where these come from: they are grouped by the first word of their names." ) : "";
		_mark.SetClass( "own", false );
		_mark.SetClass( "banned", RowChoice == CAnticheatWeapons.Banned );
		_icon.Text = kind == "stock" ? "home" : kind == "mount" ? "extension" : kind == "addon" ? "inventory_2" : kind == "name" ? "label" : "category";
		Picture( "" );
		_states.Set( RowChoice, false );
		_open.SetClass( "hidden", opened );
		_words.SetClass( "link", !opened );
	}

	static string PackDetail( JsonObject item )
	{
		var count = (int)CAnticheatUi.Number( item, "count" );
		var full = (int)CAnticheatUi.Number( item, "full" );
		var basic = (int)CAnticheatUi.Number( item, "basic" );
		var ignored = (int)CAnticheatUi.Number( item, "ignored" );
		var banned = (int)CAnticheatUi.Number( item, "banned" );
		var own = (int)CAnticheatUi.Number( item, "own" );
		var text = (count == 1 ? "1 weapon" : count + " weapons") + $": {full} full, {basic} basic, {ignored} ignored" + (banned > 0 ? $", {banned} banned" : "");
		return own > 0 ? text + $"; {own} set apart" : text;
	}

	static string KindWords( string kind )
	{
		if ( kind == "stock" ) return "Sandbox";
		if ( kind == "mount" ) return "Game mount";
		if ( kind == "addon" ) return "Addon";
		return kind == "name" ? "Grouped by name" : "Unknown source";
	}

	void ShowWeapon( JsonObject item )
	{
		RowKey = CAnticheatUi.Text( item, "key" );
		RowName = RowKey;
		RowChoice = CAnticheatUi.Text( item, "choice" );
		var why = CAnticheatUi.Text( item, "why" );
		var path = CAnticheatUi.Text( item, "path" );
		_title.Text = CAnticheatUi.Text( item, "title" );
		_title.Tooltip = path;
		var seen = (long)CAnticheatUi.Number( item, "seen" );
		var fired = (long)CAnticheatUi.Number( item, "fired" );
		var when = seen > 0L ? SuperuserLocale.Format( "held {0}", CAnticheatUi.Ago( seen ), null, null ) : SuperuserLocale.Text( "not held here yet" );
		_detail.Text = RowKey + "  ·  " + when;
		_detail.Tooltip = (seen > 0L ? "Last held " + CAnticheatUi.Exact( seen ) : "") + (fired > 0L ? "\nLast fired " + CAnticheatUi.Exact( fired ) : "");
		_mark.Text = SuperuserLocale.Text( WhyWords( why, RowChoice, CAnticheatUi.Text( item, "packChoice" ) ) );
		_mark.Tooltip = CAnticheatUi.Text( item, "state" ) == CAnticheatWeapons.Banned ? SuperuserLocale.Text( "Banned: not allowed on this server. A weapon's own choice wins over its pack's." ) : WhyTip( why );
		_mark.SetClass( "banned", CAnticheatUi.Text( item, "state" ) == CAnticheatWeapons.Banned );
		_mark.SetClass( "own", why == "weapon" || why == "exempt" || why == "judged" );
		_icon.Text = "target";
		var icon = CAnticheatUi.Text( item, "icon" );
		Picture( icon != "" && !icon.StartsWith( "mount://" ) ? icon : "" );
		_states.Set( CAnticheatUi.Text( item, "state" ), false );
		_open.SetClass( "hidden", true );
		_words.SetClass( "link", false );
	}

	static string WhyWords( string why, string choice, string packChoice )
	{
		if ( why == "weapon" && choice == CAnticheatWeapons.Banned ) return packChoice != "" && packChoice != choice ? "Banned, overrides pack" : "Banned";
		if ( why == "weapon" ) return packChoice != "" && packChoice != choice ? "Overrides pack" : "Own choice";
		if ( why == "pack" && packChoice == CAnticheatWeapons.Banned ) return "Pack banned";
		if ( why == "pack" ) return "From pack";
		if ( why == "exempt" ) return "Exempt setting";
		return why == "judged" ? "Statistics setting" : "Default";
	}

	static string WhyTip( string why )
	{
		if ( why == "exempt" ) return SuperuserLocale.Text( "The Exempt weapons setting names it, so no shot check looks at it (Banned still bans it)." );
		if ( why == "judged" ) return SuperuserLocale.Text( "The Weapons statistics judge setting names it, so it gets full checks unless it is ignored." );
		if ( why == "weapon" ) return SuperuserLocale.Text( "Its own choice wins over its pack's." );
		if ( why == "pack" ) return SuperuserLocale.Text( "It follows its pack's choice." );
		return SuperuserLocale.Text( "Nothing chooses it: basic checks." );
	}

	// The weapon's thumbnail, loaded once while the row shows it; the generic icon stays when there is none
	void Picture( string resource )
	{
		if ( resource == _picture ) return;
		_picture = resource;
		_thumb.Style.BackgroundImage = null;
		_icon.RemoveClass( "hidden" );
		if ( resource != "" ) _load = Load( resource );
	}

	async Task Load( string resource )
	{
		var texture = await Texture.LoadAsync( "thumb:" + resource );
		if ( !IsValid || _picture != resource || texture is null || !texture.IsValid() || texture.IsError ) return;
		_thumb.Style.SetBackgroundImage( texture );
		_icon.AddClass( "hidden" );
	}
}
