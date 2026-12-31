/// <summary>Stable between edits: count polls and preview changes never replace a focused action.</summary>
public sealed class SBRecordRow : Sandbox.UI.Panel
{
	SBRecordCollection _owner;
	JsonObject _row;
	int _index;
	string _id;
	SuperuserIconButton _preview;
	SuperuserChip _count;
	int _shown = -1;

	public SBRecordRow( SBRecordCollection owner, JsonObject row, int index )
	{
		_owner = owner;
		_row = row;
		_index = index;
		_id = row["id"].GetValue<string>();
		AddClass( "record-row" );
		var name = row["name"].GetValue<string>();
		System.Action inspect = () => { owner.Inspect( _row ); };
		var main = AddChild( new SuperuserButton( "", "ghost ui-content-row record-open", inspect ) );
		var color = main.AddChild<Sandbox.UI.Panel>( "record-color" );
		color.Style.BackgroundColor = SuperuserColours.Parse( row["color"].GetValue<string>() ) ?? Color.White;
		var text = main.AddChild<Sandbox.UI.Panel>( "record-caption" );
		var title = text.AddChild<Sandbox.UI.Panel>( "record-line" );
		var label = SuperuserText.Clip( title.AddChild( new Sandbox.UI.Label( name, "record-name" ) ) );
		label.Tokenize = false;
		if ( owner.Schema.Spatial ) SuperuserStatusBadge.Add( title, SBRecordCollection.Shape( row ), "muted" );
		var parts = row["parts"] as JsonArray;
		Sandbox.UI.Panel badges = null;
		var active = 0;
		List<string> hidden = null;
		for ( int i = 0; i < parts.Count; i++ )
		{
			if ( !parts[i]["enabled"].GetValue<bool>() ) continue;
			var variant = owner.Schema.Variant( parts[i]["type"].GetValue<string>() );
			if ( ++active > 3 )
			{
				hidden ??= new List<string>();
				hidden.Add( variant.Title );
				continue;
			}
			badges ??= text.AddChild<Sandbox.UI.Panel>( "record-line record-badges" );
			SuperuserStatusBadge.Add( badges, variant.Title, "info" );
		}
		if ( hidden is not null )
		{
			var more = SuperuserStatusBadge.Add( badges, "+" + hidden.Count, "muted" );
			more.AddClass( "record-overflow" );
			more.Tooltip = string.Join( "\n", hidden );
		}
		var controls = AddChild<Sandbox.UI.Panel>( "record-controls" );
		if ( owner.Schema.Spatial )
		{
			_count = SuperuserStatusBadge.Add( controls, "", "muted" );
			_count.SetChildIndex( SuperuserIcons.Add( _count, "person" ), 0 );
			_count.Tooltip = SuperuserLocale.Text( "Players inside" );
			Refresh( owner.Rows );
			var travel = ActionButton( controls, "pop-out", "Teleport to center", "travel" );
			travel.SetEnabled( owner.CanTravel, SuperuserLocale.Text( "Teleport permission required." ) );
			_preview = ActionButton( controls, "eye", "Preview bounds", "preview" );
			ActionButton( controls, "frame", "Edit bounds", "edit" );
		}
		ActionButton( controls, "delete", "Delete", "delete" ).AddClass( "record-remove" );
	}

	SuperuserIconButton ActionButton( Sandbox.UI.Panel parent, string icon, string title, string op )
	{
		System.Action act = () => { _owner.Act( _row, op ); };
		return parent.AddChild( new SuperuserIconButton( icon, SuperuserLocale.Text( title ), "", act ) );
	}

	public void Refresh( JsonArray rows )
	{
		_row = rows[_index] as JsonObject;
		if ( _count is null ) return;
		var count = _row["count"] is null ? -1 : _row["count"].GetValue<int>();
		_count.SetClass( "hidden", count < 0 );
		if ( count != _shown && count >= 0 ) _count.Set( count.ToString(), "muted" );
		_shown = count;
	}

	public override void Tick()
	{
		base.Tick();
		if ( _preview is null ) return;
		var selected = SBShapeEditor.Previewing( _owner, _id );
		if ( selected == _preview.Active ) return;
		_preview.Active = selected;
		_preview.SetIcon( selected ? "eye-off" : "eye" );
		_preview.Rename( SuperuserLocale.Text( selected ? "Hide preview" : "Preview bounds" ) );
	}
}
