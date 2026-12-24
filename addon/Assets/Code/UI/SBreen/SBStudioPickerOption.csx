/// <summary>One reusable custom cell in the shared table's row pool. Display values are always literal text.</summary>
public sealed class SBStudioPickerOption : Sandbox.UI.Panel
{
	Sandbox.UI.Label _name;
	Sandbox.UI.Label _description;
	Sandbox.UI.Label _icon;
	Sandbox.UI.Panel _sample;
	SuperuserChip _group;
	SuperuserButton _play;
	SuperuserIconButton _locate;
	string _path;
	string _thumbnail;

	public SBStudioPickerOption( SBStudioPicker picker )
	{
		AddClass( "picker-option" );
		_icon = SuperuserIcons.Add( this, "" );
		_sample = AddChild<Sandbox.UI.Panel>( "picker-sample" );
		var copy = AddChild<Sandbox.UI.Panel>( "picker-copy" );
		_name = SuperuserText.Clip( copy.AddChild( new Sandbox.UI.Label( "", "picker-name" ) ) );
		_description = SuperuserText.Clip( copy.AddChild( new Sandbox.UI.Label( "", "picker-description" ) ) );
		_name.Tokenize = false;
		_description.Tokenize = false;
		_group = SuperuserStatusBadge.Add( this, "", "muted" );
		System.Action play = () => picker.PreviewSound( _path );
		_play = AddChild( new SuperuserButton( SuperuserLocale.Text( "Play" ), "ghost", play ) );
		_play.AcceptsFocus = false;
		System.Action highlight = () => picker.PreviewPanel( _path );
		_locate = AddChild( new SuperuserIconButton( "eye", SuperuserLocale.Text( "Highlight panel" ), "", highlight ) );
		_locate.AcceptsFocus = false;
	}

	public void Bind( SuperuserTableRow row )
	{
		_thumbnail = "";
		if ( row is null ) return;
		var text = row.CellAt( 0 );
		var group = row.CellAt( 3 );
		_name.Text = text;
		_description.Text = row.CellAt( 1 );
		_group.Set( row.CellAt( 2 ), "muted" );
		_path = text;
		_play.SetClass( "hidden", group != "game.sounds" || !SBStudioInventoryAssets.SoundPath( text ) );
		_locate.SetClass( "hidden", group != "game.panels" );
		var icon = group == "game.icons" ? text : "";
		_icon.SetClass( "hidden", SuperuserIcons.Glyph( icon ) == "" );
		SuperuserIcons.Set( _icon, icon );
		var color = group == "effects" ? SBTextEffects.Hex( text ) : "";
		if ( group == "game.colours" )
			color = text.StartsWith( "#" ) ? text : SBPalette.Call( "color.named", new List<SBValue> { SBDataValue.Text( text ) } ).Text;
		var swatch = color != "";
		var thumb = (group == "game.models" || group == "game.weapons" || group == "game.entities")
			&& !text.Contains( ':' ) && !text.Contains( ".." ) && (text.EndsWith( ".vmdl" ) || text.EndsWith( ".sent" ) || text.EndsWith( ".prefab" ));
		_sample.Style.BackgroundImage = null;
		_sample.Style.BackgroundColor = swatch ? SBPreviewInk.Ink( color ) : Color.Transparent;
		_sample.SetClass( "hidden", !swatch && !thumb );
		if ( !thumb ) return;
		_thumbnail = text;
		var load = Thumbnail( text );
	}

	async Task Thumbnail( string path )
	{
		var texture = await Texture.LoadAsync( "thumb:" + path );
		if ( IsValid && _thumbnail == path && texture.IsValid() && !texture.IsError ) _sample.Style.SetBackgroundImage( texture );
	}
}
