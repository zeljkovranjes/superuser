/// <summary>
/// One area row of the Area Manager (pooled: made once, handed an area on each change): a tick for picking it, its
/// outline colour, its name, what it restricts, and "off" or "every map". The tick picks it, the frame edits
/// its shape, and the row opens its rules and messages.
/// </summary>
public sealed class SuperuserAreasRow : Sandbox.UI.Panel
{
	SuperuserAreasSection _section;
	Sandbox.UI.Panel _tick;
	Sandbox.UI.Panel _chip;
	Sandbox.UI.Label _name;
	Sandbox.UI.Label _rules;
	Sandbox.UI.Label _size;
	Sandbox.UI.Label _state;
	bool _ticked;

	/// <summary>The area's name ("" while the row is unused).</summary>
	public string Area { get; private set; } = "";

	public SuperuserAreasRow( SuperuserAreasSection section )
	{
		_section = section;
		AddClass( "areas-row" );
		_tick = AddChild<Sandbox.UI.Panel>( "areas-tick" );
		var box = _tick.AddChild<Sandbox.UI.Panel>( "areas-box" );
		var check = box.AddChild( new Sandbox.UI.Label( SuperuserIcons.Glyph( "check" ) ) );
		check.AddClass( "areas-check" );
		_tick.Tooltip = SuperuserLocale.Text( "Pick for changing several at once" );
		System.Action pick = Ticked;
		_tick.AddEventListener( "onclick", pick );
		_chip = AddChild<Sandbox.UI.Panel>( "areas-chip" );
		_name = SuperuserText.Clip( AddChild( new Sandbox.UI.Label( "" ) ) );
		_name.AddClass( "areas-name" );
		_rules = SuperuserText.Clip( AddChild( new Sandbox.UI.Label( "" ) ) );
		_rules.AddClass( "areas-rules" );
		_size = SuperuserText.Clip( AddChild( new Sandbox.UI.Label( "" ) ) );
		_size.AddClass( "areas-size" );
		_state = AddChild( new Sandbox.UI.Label( "" ) );
		_state.AddClass( "areas-state" );
		System.Action edit = () => { if ( Area != "" ) _section.EditArea( Area ); };
		AddChild( new SuperuserIconButton( "frame", SuperuserLocale.Text( "Edit shape on map" ), "", edit ) );
		System.Action open = Clicked;
		AddEventListener( "onclick", open );
	}

	void Ticked()
	{
		_ticked = true;
		if ( Area != "" ) _section.Pick( Area );
	}

	void Clicked()
	{
		// The tick's click comes here too, after the tick's own
		if ( _ticked )
		{
			_ticked = false;
			return;
		}
		if ( Area != "" ) _section.OpenArea( Area );
	}

	/// <summary>Shows an area (a row of areas.list; null hides the row).</summary>
	public void Show( JsonObject item, bool alternate )
	{
		SetClass( "hidden", item is null );
		if ( item is null )
		{
			Area = "";
			return;
		}
		Area = SuperuserMenuHostRows.Text( item, "name" );
		SetClass( "alt", alternate );
		var on = item["enabled"] is null || item["enabled"].GetValue<bool>();
		var local = item["local"] is null || item["local"].GetValue<bool>();
		var editing = item["editing"] is not null && item["editing"].GetValue<bool>();
		SetClass( "off", !on );
		var picked = _section.IsPicked( Area );
		SetClass( "picked", picked );
		SetClass( "current", _section.IsActive( Area ) );
		_tick.SetClass( "on", picked );
		_chip.Style.BackgroundColor = SuperuserColours.Parse( SuperuserMenuHostRows.Text( item, "colour" ) ) ?? Color.White;
		_name.Text = Area;
		_size.Text = SuperuserLocale.Format( "{0} points, {1} u high", item["points"].GetValue<int>().ToString(), item["height"].GetValue<int>().ToString(), null );
		var rules = SuperuserMenuHostRows.Text( item, "rules" );
		var message = SuperuserMenuHostRows.Text( item, "message" );
		_rules.Text = rules != "" ? rules : message != "" ? SuperuserLocale.Text( "Message: " ) + message : SuperuserLocale.Text( "No rules" );
		_state.Text = editing ? SuperuserLocale.Text( "Being drawn" ) : !on ? SuperuserLocale.Text( "Off" ) : !local ? SuperuserLocale.Text( "Every map" ) : "";
		Tooltip = SuperuserLocale.Text( "Open " ) + Area;
	}
}
