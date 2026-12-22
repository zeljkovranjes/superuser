/// <summary>Stable presentation identity; the VM itself never sees native controls or panel state.</summary>
public sealed class SBGuiNode
{
	public string Id, Kind, Parent, Style, Drag, Text, Hint;
	public int Order, Children, Columns, Index;
	public double Value, Low, High;
	public string[] Choices;
	public bool Bottom;
	public string Draft;
	public int Caret;
	public bool Focused;
	public float Scroll;
	public string[] Frames;
	public double Seconds, Start;
	public int Serial;

	public string Animation( double now )
	{
		if ( Frames is null ) return Style;
		var step = Math.Clamp( (now - Start) / Seconds, 0.0, 1.0 );
		return Frames[(int)(step * (Frames.Length - 1))];
	}

	public void Update( List<SBValue> args, Dictionary<string, SBValue> named )
	{
		Children = 0;
		Drag = named.ContainsKey( "drag" ) ? named["drag"].Text : "";
		if ( Drag != "" && Drag != "move" && Drag != "resize" ) throw new Exception( "Unknown GUI grip." );
		Bottom = named.ContainsKey( "bottom" ) && named["bottom"].Text == "true";
		Hint = named.ContainsKey( "placeholder" ) ? SBChatText.Clean( named["placeholder"].Text, 128 ) : "";
		var columns = named.ContainsKey( "columns" ) ? SuperuserArgumentParser.ReadInteger( named["columns"].Text ) : 2;
		if ( columns < 1 || columns > 12 ) throw new Exception( "Use 1–12 grid columns." );
		Columns = (int)columns;
		switch ( Kind )
		{
			case "gui.entry":
				if ( !Focused || Draft is null ) Draft = SBChatText.Clean( args[1].Text, 1024 );
				Text = Draft;
				break;
			case "gui.button": case "gui.toggle": Text = args[1].Text; break;
			case "gui.image": case "gui.icon": case "gui.text": Text = args[0].Text; break;
			case "gui.avatar": Text = SBDataValue.Handle( args[0] ); break;
			case "gui.shape":
				Text = args[0].Text;
				if ( !SBGuiSurface.In( Text, "rect circle line" ) ) throw new Exception( "Unknown GUI shape." );
				break;
			case "gui.select":
				if ( Text != args[2].Text ) { Text = args[2].Text; Choices = Text.Split( ',' ); }
				var index = SuperuserArgumentParser.ReadInteger( args[1].Text );
				if ( Choices.Length > 32 || index < 0 || index >= Choices.Length ) throw new Exception( "Invalid GUI selection." );
				Index = (int)index;
				break;
			case "gui.slider":
				Low = SuperuserArgumentParser.ReadNumber( args[2].Text );
				High = SuperuserArgumentParser.ReadNumber( args[3].Text );
				if ( Low < -1000000 || High > 1000000 || Low >= High ) throw new Exception( "Invalid GUI slider limits." );
				Value = Math.Clamp( SuperuserArgumentParser.ReadNumber( args[1].Text ), Low, High );
				break;
			case "gui.progress": case "gui.ring": Value = Math.Clamp( SuperuserArgumentParser.ReadNumber( args[0].Text ), 0.0, 1.0 ); break;
		}
	}
}
