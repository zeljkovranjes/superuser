/// <summary>Shared by the page checker, projected client lease and retained studio controls.</summary>
public static class SBWorkbenchRules
{
	public const int TextLimit = 1024;
	public const int MultilineLimit = 2048;
	public const int TransferLimit = SBVm.MaximumText;
	public const int DocumentLimit = SBDesign.PortableMaximum;

	public static bool Panel( SBProgram program, string id, string permission )
	{
		if ( !permission.StartsWith( program.Id + "." ) || !program.Gui.Surfaces.ContainsKey( id ) ) return false;
		var surface = program.Gui.Surfaces[id];
		return surface.Layer == "panel" && surface.Perm == permission;
	}

	// GuiPart removes authority-bearing strings. A client needs both a projected page permission
	// and the matching filtered panel bit, never a permission inferred from a script value.
	public static bool Granted( SBProgram program, string id, string permission, int mask, Guid version )
	{
		if ( version == Guid.Empty || (mask & SBGuiGrant.Input) == 0 || !permission.StartsWith( program.Id + "." ) || !program.Gui.Surfaces.ContainsKey( id ) ) return false;
		var surface = program.Gui.Surfaces[id];
		return surface.Layer == "panel" && (surface.Perm == "" || surface.Perm == permission) && (mask & surface.Bit) != 0;
	}

	public static bool Live( Guid lease, Guid version, int granted, int mask, bool hidden, bool menu, bool obstructed, bool paused ) =>
		lease != Guid.Empty && lease == version && granted == mask && !hidden && menu && !obstructed && !paused;

	static int Slot( string part )
	{
		switch ( part )
		{
			case "toolbar": return 1;
			case "tools": return 2;
			case "layers": return 4;
			case "canvas": case "screen": return 8;
			case "inspector": return 16;
			case "footer": return 32;
		}
		return 0;
	}

	public static void Validate( SBGuiTree tree )
	{
		var slots = 0;
		foreach ( var node in tree.Ordered )
		{
			var region = node.Kind == "gui.region";
			if ( region && !Text( node.Hint, TransferLimit, false ) ) throw new Exception( "Use a visible single-line region title." );
			if ( node.Parent == "" )
			{
				if ( !region || node.Text != "frame" || node.Order != 0 ) throw new Exception( "Use one studio frame." );
				continue;
			}
			var parent = tree.Nodes[node.Parent];
			var part = parent.Kind == "gui.region" ? parent.Text : "";
			if ( part == "frame" )
			{
				var slot = region ? Slot( node.Text ) : 0;
				if ( slot == 0 || (slots & slot) != 0 ) throw new Exception( "Unknown or repeated studio region." );
				slots |= slot;
			}
			else if ( part == "canvas" || part == "screen" || part == "" )
			{
				if ( region || node.Kind == "gui.field" ) throw new Exception( "Use ordinary GUI nodes inside the preview." );
			}
			else if ( region )
			{
				if ( node.Text == "section" && (part == "inspector" || part == "layers") ) continue;
				if ( node.Text == "tools" && part != "tools" ) continue;
				throw new Exception( "Invalid studio region nesting." );
			}
			else if ( node.Kind != "gui.field" ) throw new Exception( "Use studio fields outside the preview." );
		}
		if ( (slots & 8) == 0 ) throw new Exception( "Add a canvas or screen to the studio frame." );
	}

	public static bool Text( string value, int limit, bool multiline )
	{
		if ( value is null || value.Length > limit ) return false;
		if ( !multiline ) return SBReader.VisibleLabel( value );
		for ( int i = 0; i < value.Length; i++ )
		{
			var c = value[i];
			if ( c == '\n' || c == '\r' || c == '\t' ) continue;
			if ( c >= 8234 && c <= 8238 || c >= 8294 && c <= 8297 ) return false;
			if ( char.IsControl( c ) || char.IsLowSurrogate( c ) ) return false;
			if ( char.IsHighSurrogate( c ) && (++i == value.Length || !char.IsLowSurrogate( value[i] )) ) return false;
		}
		return true;
	}

	public static bool Transfer( string value, bool document ) => Text( value, document ? DocumentLimit : TransferLimit, true );

	public static bool Number( SBGuiNode node, string value )
	{
		if ( !(node.Low >= -1000000 && node.Low < node.High && node.High <= 1000000) || !SuperuserArgumentParser.IsNumber( value ) ) return false;
		var number = SuperuserArgumentParser.ReadNumber( value );
		return number >= node.Low && number <= node.High;
	}

	public static string Key( string option )
	{
		var split = option.IndexOf( '|' );
		return split < 0 ? option : option.Substring( 0, split );
	}

	public static string Label( string option )
	{
		var split = option.IndexOf( '|' );
		return split < 0 ? option : option.Substring( split + 1 );
	}

	static bool SameKey( string a, string b )
	{
		var i = 0;
		while ( i < a.Length && i < b.Length && a[i] == b[i] && a[i] != '|' ) i++;
		return (i == a.Length || a[i] == '|') && (i == b.Length || b[i] == '|');
	}

	static bool Options( SBGuiNode node )
	{
		var choices = node.Choices;
		if ( choices is null || choices.Length == 0 || choices.Length > 32 || node.Text.Contains( '|' ) ) return false;
		var found = node.Text == "" && (node.Field == "choice" || node.Field == "icons" || node.Field == "targetChoice" || node.Field == "designs" || node.Field == "liveDesigns");
		for ( int i = 0; i < choices.Length; i++ )
		{
			var item = choices[i];
			if ( !Text( item, TextLimit, false ) || string.IsNullOrWhiteSpace( item ) || item[0] == '|' || item[item.Length - 1] == '|' ) return false;
			for ( int j = 0; j < i; j++ ) if ( SameKey( choices[j], item ) ) return false;
			if ( SameKey( item, node.Text ) ) found = true;
		}
		return found;
	}

	public static bool Valid( SBGuiNode node )
	{
		if ( node.Kind != "gui.field" || !Text( node.Caption, TextLimit, false ) || !Text( node.Hint, TextLimit, false ) ) return false;
		switch ( node.Field )
		{
			case "text": case "note": case "confirm": case "template": return Text( node.Text, TextLimit, false );
			case "stat": return Text( node.Text, 129, false );
			case "person": case "team": case "requiredRole": return Text( node.Text, 64, false );
			case "symbol": return Text( node.Text, 40, false );
			case "prompt": return Text( node.Text, 40, false ) && (node.Choices is null || node.Choices.Length == 1 && Text( node.Choices[0], 64, false ));
			case "role": case "permission": case "player": case "target": return Text( node.Text, SuperuserKey.MaximumLength, false );
			case "multiline": return Text( node.Text, MultilineLimit, true );
			case "automatic": case "number": case "slider": return Number( node, node.Text ) && (node.Field != "slider" || (float)node.Low < (float)node.High);
			case "toggle": case "layer": return node.Text == "true" || node.Text == "false";
			case "color": return SuperuserPrefixColor.ParseHex( node.Text ) >= 0;
			case "optionalColor": return node.Text == "" || SuperuserPrefixColor.ParseHex( node.Text ) >= 0;
			case "designs": case "liveDesigns": case "targetChoice": case "choice": case "tabs": case "icons": return Options( node );
			case "action": case "icon": return Text( node.Text, TextLimit, false );
			case "import": case "export": return Transfer( node.Text, false );
		}
		return false;
	}
}
