/// <summary>Only checked declarations enter the display projection. No raw settings or permission lists.</summary>
public sealed class SBGuiDefinition
{
	public Dictionary<string, SBGuiSurface> Surfaces = new Dictionary<string, SBGuiSurface>();
	public Dictionary<string, Dictionary<string, string>> Styles = new Dictionary<string, Dictionary<string, string>>();
	public HashSet<string> Replaces = new HashSet<string>();
	public List<string> Images = new List<string>();
	public SBGuiSource Projection = new SBGuiSource();
	public Dictionary<string, string> Targets = new Dictionary<string, string>();
	public string ChatSurface => Targets.ContainsKey( "chat" ) ? Targets["chat"] : "";
	public bool Stock;
	public SBDesignSchema Designs;
	public Dictionary<string, string> Gates;
	public HashSet<string> Templates;

	public void Template( SBNode node )
	{
		Templates ??= new HashSet<string>();
		var surface = node.Children[0];
		if ( surface.Op != "literal" || !SBParser.IsId( surface.Name ) || !Templates.Add( surface.Name ) )
			throw new Exception( node.Site.At + "Declare a template once per literal display surface." );
	}

	public void Gate( SBNode node )
	{
		Gates ??= new Dictionary<string, string>();
		var surface = node.Children[0];
		var setting = node.Children[1];
		if ( surface.Op != "literal" || setting.Op != "literal" || !SBParser.IsId( surface.Name ) || !SBParser.IsId( setting.Name ) || Gates.ContainsKey( surface.Name ) )
			throw new Exception( node.Site.At + "Use a literal surface id and one boolean setting per gate." );
		Gates.Add( surface.Name, setting.Name );
	}

	List<SBNode> _pushes;
	string _audience;
	public bool Mixed;

	public string Image( SBNode arg )
	{
		var domain = arg.Op == "literal" && arg.Name.Length <= SBMediaPolicy.MaxUrl ? SBWebPolicy.DocumentHost( arg.Name ) : "";
		if ( domain == "" ) throw new Exception( arg.Site.At + "Use a literal public HTTPS image URL." );
		if ( Images.Contains( arg.Name ) ) return domain;
		if ( Images.Count >= 8 ) throw new Exception( arg.Site.At + "At most eight GUI image sources." );
		Images.Add( arg.Name );
		return domain;
	}

	// Handlers are checked before the declarations. Resolve names after all surfaces are known.
	public void TrackPush( SBNode call )
	{
		_pushes ??= new List<SBNode>();
		_pushes.Add( call );
	}

	public void Validate( SBProgram program )
	{
		if ( Designs is not null && program.Capabilities.Contains( "gui.chatPreview" ) ) Designs.Validate = design => SBChatSurface.Validate( design );
		if ( Gates is not null ) foreach ( var id in Gates.Keys )
		{
			if ( !Surfaces.ContainsKey( id ) ) throw new Exception( "1:1: gui.gate needs a declared surface: " + id + "." );
			var found = false;
			foreach ( var setting in program.Settings ) if ( setting.Name == Gates[id] && setting.Type == "bool" ) { found = true; break; }
			if ( !found ) throw new Exception( "1:1: gui.gate needs a declared boolean setting: " + Gates[id] + "." );
		}
		if ( Templates is not null )
		{
			foreach ( var id in Templates )
				if ( !Surfaces.ContainsKey( id ) ) throw new Exception( "1:1: gui.template needs a declared surface: " + id + "." );
			new SBGuiTemplateCheck().Check( program );
		}
		foreach ( var target in Targets.Values ) if ( !Surfaces.ContainsKey( target ) ) throw new Exception( "1:1: Use a declared replacement surface." );
		if ( Mixed ) foreach ( var area in Replaces )
			if ( !Targets.ContainsKey( area ) ) throw new Exception( "1:1: Say which panel replaces " + area + ": gui.replaces(\"" + area + "\", surface:\"scores\")." );
		if ( Replaces.Contains( "chat" ) )
		{
			if ( !program.Capabilities.Contains( "events.gui.chat" ) ) throw new Exception( "1:1: Replacing chat requires a gui.chat handler." );
			var owner = "";
			foreach ( var surface in Surfaces.Values )
			{
				if ( surface.Layer != "hud" && surface.Layer != "panel" || ChatSurface != "" && ChatSurface != surface.Id ) continue;
				if ( owner != "" ) throw new Exception( "1:1: Say which panel replaces chat: gui.replaces(\"chat\", surface:\"messages\")." );
				owner = surface.Id;
			}
			if ( owner == "" ) throw new Exception( "1:1: Chat must belong to a HUD or panel surface." );
			Targets["chat"] = owner;
		}
		if ( _pushes is null ) return;
		foreach ( var call in _pushes )
		{
			SBNode scope = null;
			foreach ( var arg in call.Children ) if ( arg.Key == "surface" ) scope = arg;
			if ( scope is not null )
			{
				if ( scope.Op != "literal" || !Surfaces.ContainsKey( scope.Name ) ) throw new Exception( scope.Site.At + "Use a literal declared GUI surface id." );
			}
			else if ( Mixed )
			{
				var first = call.Name == "gui.push" ? "player, " : "";
				throw new Exception( call.Site.At + "Say which panel this is for: " + call.Name + "(" + first + "\"key\", value, surface:\"staff\")." );
			}
		}
		_pushes = null;
	}

	public void Add( SBChecker checker, SBNode node )
	{
		var spec = SBCatalog.Find( node.Name );
		if ( spec is null || spec.Context != "view" ) throw new Exception( node.Site.At + "Expected GUI declaration." );
		var view = new SBView { Kind = node.Name };
		var position = 0;
		if ( node.Children is not null ) foreach ( var child in node.Children )
		{
			var slot = child.Key == "" ? position++ : spec.Keys.IndexOf( child.Key );
			if ( slot < 0 || slot >= spec.Keys.Count || child.Key == "" && slot >= spec.Positional || view.Args.ContainsKey( spec.Keys[slot] ) )
				throw new Exception( child.Site.At + "Unknown or repeated GUI argument." );
			var field = spec.Keys[slot];
			var neg = child.Op == "unary" && child.Name == "-" && spec.Types[slot] == "int";
			var literal = neg ? child.Children[0] : child;
			if ( literal.Op != "literal" || literal.Type != spec.Types[slot] ) throw new Exception( child.Site.At + "Use a literal " + spec.Types[slot] + " for " + field );
			if ( field == "perm" )
			{
				if ( !literal.Name.StartsWith( checker.Program.Id + "." ) ) throw new Exception( child.Site.At + "Use a local GUI permission." );
				checker.Permission( child.Site, literal.Name );
			}
			view.Args[field] = neg ? "-" + literal.Name : literal.Name;
		}
		for ( int i = 0; i < spec.Keys.Count; i++ )
			if ( spec.Required[i] && !view.Args.ContainsKey( spec.Keys[i] ) ) throw new Exception( node.Site.At + "Missing " + spec.Keys[i] );
		try { Declare( view ); }
		catch ( Exception error ) { throw new Exception( node.Site.At + error.Message ); }
		checker.Capability( node.Name );
		if ( node.Name == "gui.surface" ) checker.Capability( "gui:" + view.Args["layer"] );
		if ( node.Name == "gui.replaces" ) checker.Capability( "replaces:" + view.Args["area"] );
	}

	void Declare( SBView view )
	{
		if ( view.Kind == "gui.surface" )
		{
			var surface = new SBGuiSurface( new SBViewWire { Spec = view }, 1 << Surfaces.Count );
			if ( Surfaces.Count >= 8 || Surfaces.ContainsKey( surface.Id ) ) throw new Exception( "Use up to eight distinct GUI surface ids." );
			_audience ??= surface.Perm;
			if ( _audience != surface.Perm ) Mixed = true;
			Surfaces.Add( surface.Id, surface );
		}
		else if ( view.Kind == "gui.style" )
		{
			var key = view.Args["class"];
			if ( !SBParser.IsId( key ) || Styles.Count >= 64 || Styles.ContainsKey( key ) ) throw new Exception( "Use up to 64 distinct GUI style ids." );
			Styles.Add( key, SBGuiCss.Parse( view.Args["css"] ) );
		}
		else
		{
			var area = view.Args["area"];
			if ( area == "crosshair" ) throw new Exception( "Sandbox paints the crosshair inside the weapon; draw an extra crosshair instead, or use panel:<name> in games with a crosshair panel." );
			if ( Replaces.Count >= 24 || !SBGuiSurface.In( area, "chat scoreboard nameplates vitals ammo inventory killfeed notices toolinfo pickups ownerlabel hints" )
				&& !SBHudSelector.Valid( area ) || !Replaces.Add( area ) )
				throw new Exception( "Unknown or duplicate GUI replacement." );
			if ( area != "chat" && area != "scoreboard" && area != "nameplates" ) Stock = true;
			if ( view.Args.ContainsKey( "surface" ) ) Targets.Add( area, view.Args["surface"] );
		}
	}
}
