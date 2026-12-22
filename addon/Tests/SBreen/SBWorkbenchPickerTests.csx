/// <summary>Exercise optional local studios through their projected client, not hard-coded copies of their modules.</summary>
public static class SBWorkbenchPickerTests
{
	public static string Shipped( List<string> bundles )
	{
		var rendered = 0;
		foreach ( var source in bundles )
		{
			if ( !source.Contains( "ui.workbench" ) ) continue;
			var full = SBCompiler.Compile( source );
			var program = SBCompiler.Compile( full.GuiSource );
			if ( program.Gui.Designs is null ) continue;
			foreach ( var surface in program.Gui.Surfaces.Values )
			{
				if ( surface.Layer != "panel" ) continue;
				var run = new SBGuiRun( program, surface, new SBGuiState(), new SBGuiReadout() ) { Workbench = true, Designs = new SBDesignSession( program.Gui.Designs ) };
				var id = SBDataValue.Text( surface.Id );
				run.Fire( "gui.open", id );
				Draw( run, "Initial design" );
				string picker = "";
				foreach ( var node in run.Tree.Ordered ) if ( node.Field == "designs" ) picker = node.Id;
				if ( picker == "" ) continue;
				foreach ( var name in program.Gui.Designs.Presets.Keys )
				{
					run.Fire( "gui.change", id, SBDataValue.Text( picker ), SBDataValue.Text( name ) );
					Draw( run, name );
					if ( run.Designs.Info( "name" ) != name ) throw new Exception( "The picker did not select " + name );
					foreach ( var field in run.Tree.Ordered )
					{
						if ( field.Kind != "gui.field" || field.Field != "choice" || field.Parent == "" || run.Tree.Nodes[field.Parent].Text != "inspector" ) continue;
						var choices = field.Choices;
						foreach ( var choice in choices )
						{
							run.Fire( "gui.change", id, SBDataValue.Text( field.Id ), SBDataValue.Text( SBWorkbenchRules.Key( choice ) ) );
							Draw( run, name + " / " + choice );
							rendered++;
						}
						break;
					}
				}
			}
		}
		return "Rendered " + rendered + " preset and inspector combinations in projected editors.";
	}

	static void Draw( SBGuiRun run, string design )
	{
		run.Dirty = true;
		run.Render( run.Renders + 1 );
		foreach ( var node in run.Tree.Ordered )
			if ( node.Kind == "gui.field" && !SBWorkbenchRules.Valid( node ) ) throw new Exception( design + " disabled " + node.Id + " (" + node.Field + "): " + node.Text );
	}

	public static List<string> Run()
	{
		var failures = new List<string>();
		var field = new SBGuiNode { Kind = "gui.field", Field = "designs", Caption = "Design", Text = "", Hint = "", Choices = new[] { "Original", "My design" } };
		if ( !SBWorkbenchRules.Valid( field ) ) failures.Add( "An unnamed draft disabled the design picker." );
		field.Text = "Deleted";
		if ( SBWorkbenchRules.Valid( field ) ) failures.Add( "The design picker accepted a missing option." );
		var state = new SBGuiState();
		var key = new string( 'a', 64 ) + ":" + new string( 'b', 64 );
		state.Set( "sample:" + key, "42" );
		var run = new SBGuiRun( null, null, state, null ) { Workbench = true };
		if ( SBGuiBinding.Value( run, key ) != "42" ) failures.Add( "A long public key lost its preview value." );
		return failures;
	}
}
