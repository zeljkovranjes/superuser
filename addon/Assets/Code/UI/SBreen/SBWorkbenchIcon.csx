/// <summary>Unknown glyphs are never paths. Geometry options use a small alignment diagram.</summary>
public static class SBWorkbenchIcon
{
	public static SuperuserAction Add( Sandbox.UI.Panel parent, string name, string title, System.Action press )
	{
		if ( SuperuserIcons.Glyph( name ) != "" ) return parent.AddChild( new SuperuserIconButton( name, title, "", press ) );
		var button = parent.AddChild( new SuperuserAction() );
		button.BindAction( press );
		button.AddClass( "superuser-icon-button wb-diagram" );
		button.Tooltip = title;
		var face = button.AddChild<Sandbox.UI.Panel>( "wb-face" );
		if ( name == "row" || name == "inline" || name == "column" || name == "stacked" )
		{
			var vertical = name == "column" || name == "stacked";
			for ( int i = 0; i < 3; i++ ) Bar( face, 1 + i * 6, 2, 4, 14, vertical );
		}
		else if ( name == "distribute-x" || name == "distribute-y" )
		{
			for ( int i = 0; i < 3; i++ ) Bar( face, 1 + i * 7, 2 + i, 2, 14 - 2 * i, name == "distribute-y" );
		}
		else if ( SBGuiSurface.In( name, "align-left align-center align-right align-top align-middle align-bottom" ) )
		{
			var vertical = name == "align-top" || name == "align-middle" || name == "align-bottom";
			var edge = name == "align-left" || name == "align-top" ? 0 : name == "align-right" || name == "align-bottom" ? 2 : 1;
			Bar( face, 1 + edge * 7, 0, 2, 18, vertical );
			Bar( face, 1 + edge * 2, 3, 12, 4, vertical );
			Bar( face, 1 + edge * 4, 11, 8, 4, vertical );
		}
		else if ( SBGuiSurface.In( name, "top-left top top-right left center right bottom-left bottom bottom-right above below" ) )
		{
			face.AddClass( "wb-bounds" );
			var x = name.EndsWith( "left" ) ? 1 : name.EndsWith( "right" ) ? 9 : 5;
			var y = name.StartsWith( "top" ) || name == "above" ? 1 : name.StartsWith( "bottom" ) || name == "below" ? 9 : 5;
			Bar( face, x, y, 6, 6, false );
		}
		else
		{
			SuperuserIcons.Add( face, "help" );
			button.SetEnabled( false, SuperuserLocale.Text( "Unknown icon" ) );
		}
		return button;
	}

	public static SuperuserModal Pick( Sandbox.UI.Panel parent, string selected, System.Action<string> choose )
	{
		var modal = SuperuserModal.Open( parent, "md", SuperuserLocale.Text( "Choose an icon" ), "" );
		var grid = modal.Body.AddChild<Sandbox.UI.Panel>();
		grid.Style.Set( "flex-wrap", "wrap" );
		foreach ( var name in "person star star-filled heart heart-filled flag moderation lock unlock eye eye-off mic-off fly globe map home frame timer wireless wifi-off bell message reply report inbox thumbs-up thumbs-down check close warning help ban strike grid settings sort filter more search module add remove edit save copy paste delete arrow-left chevron-up chevron-down chevron-left chevron-right undo redo reset restore upload download pop-out window-pin window-maximize window-minimize window-restore height code superuser-mark".Split( ' ' ) )
		{
			var key = name;
			System.Action pick = () => { if ( modal.Layer.IsClosing ) return; choose.Invoke( key ); modal.Close(); };
			Add( grid, name, name.Replace( '-', ' ' ), pick ).SetClass( "active", selected == name );
		}
		System.Action cancel = modal.Close;
		modal.AddAction( SuperuserLocale.Text( "Cancel" ), "secondary", cancel );
		return modal;
	}

	static void Bar( Sandbox.UI.Panel face, int x, int y, int width, int height, bool transpose )
	{
		var bar = face.AddChild<Sandbox.UI.Panel>( "wb-mark" );
		bar.Style.Left = Length.Pixels( transpose ? y : x );
		bar.Style.Top = Length.Pixels( transpose ? x : y );
		bar.Style.Width = Length.Pixels( transpose ? height : width );
		bar.Style.Height = Length.Pixels( transpose ? width : height );
	}
}
