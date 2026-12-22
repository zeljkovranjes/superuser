/// <summary>Only surface declarations and their scoped replacements vary by audience.
/// Shared handlers and the zero-default sync schema remain one checked program.</summary>
public sealed class SBGuiSource
{
	List<int> _spans;
	List<string> _areas;
	int _surface;
	public int Prefix;

	// Record source spans while parsing, before resolving forward references to surfaces.
	public void Declare( SBNode view, int start, int end, int lines )
	{
		if ( view.Name != "gui.surface" && view.Name != "gui.replaces" ) return;
		_spans ??= new List<int>();
		_areas ??= new List<string>();
		var area = "";
		if ( view.Name == "gui.replaces" )
		{
			foreach ( var child in view.Children )
				if ( child.Key == "" || child.Key == "area" ) { area = child.Name; break; }
		}
		_spans.Add( start );
		_spans.Add( end );
		_spans.Add( view.Name == "gui.surface" ? 1 << _surface++ : 0 );
		_spans.Add( lines );
		_areas.Add( area );
	}

	public void Template( string surface, int start, int end, int lines )
	{
		_spans ??= new List<int>();
		_areas ??= new List<string>();
		_spans.Add( start );
		_spans.Add( end );
		_spans.Add( -1 );
		_spans.Add( lines );
		_areas.Add( surface );
	}

	public static string Filter( SBProgram program, int mask )
	{
		var gui = program.Gui;
		var available = (1 << gui.Surfaces.Count) - 1;
		if ( (mask & available) == 0 ) return "";
		var source = program.GuiSource;
		if ( (mask & available) == available ) return source;
		var index = gui.Projection;
		var result = new StringBuilder();
		var next = 0;
		for ( int i = 0; i < index._areas.Count; i++ )
		{
			var bit = index._spans[4 * i + 2];
			if ( bit < 0 ) bit = gui.Surfaces[index._areas[i]].Bit;
			if ( bit == 0 )
			{
				var area = index._areas[i];
				if ( !gui.Targets.ContainsKey( area ) ) continue;
				bit = gui.Surfaces[gui.Targets[area]].Bit;
			}
			if ( (mask & bit) != 0 ) continue;
			result.Append( source, next, index.Prefix + index._spans[4 * i] - next );
			result.Append( '\n', index._spans[4 * i + 3] );
			next = index.Prefix + index._spans[4 * i + 1];
		}
		result.Append( source, next, source.Length - next );
		return result.ToString();
	}
}
