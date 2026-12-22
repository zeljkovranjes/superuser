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
	public string Field, Caption, Grip;
	public bool Resize;
	public bool Hidden, Missing, Combined;
	public string RankInk;
	public int DisplayIndex;
	public double Tint = -1;

	public SBGuiNode Instance( string subject ) => new SBGuiNode
	{
		Id = Id, Parent = Parent, Order = Order, Serial = Serial, Kind = Kind, Style = Style, Children = Children,
		Text = Kind == "gui.portrait" ? subject : Text, Hint = Hint, Columns = Columns, Value = Value, Inline = Inline,
		Grip = "", Drag = ""
	};
	public Dictionary<string, string> Inline;
	string _template, _prefix, _options;
	SBDesign _design;
	int _revision;
	Dictionary<string, string> _paint;
	string _css;

	public void Paint( string template, string prefix, SBDesign design, int revision )
	{
		if ( Inline is not null ) throw new Exception( "Use one dynamic style per node." );
		if ( template != _template || prefix != _prefix || design != _design || revision != _revision )
		{
			// Most edits change one node. The rest keep their parsed style, and with it their panel's.
			var css = SBGuiBinding.Css( template, design, prefix );
			if ( css != _css ) _paint = SBGuiCss.Parse( css );
			_css = css;
			_template = template;
			_prefix = prefix;
			_design = design;
			_revision = revision;
		}
		Inline = _paint;
	}

	static double Read( SBValue value ) => SuperuserArgumentParser.ReadNumber( value.Text );
	static string N( double value ) => SuperuserArgumentParser.Format( Math.Round( value * 1000 ) / 1000 );

	void Line( List<SBValue> args )
	{
		var x = Math.Clamp( Read( args[0] ), -2048, 2048 );
		var y = Math.Clamp( Read( args[1] ), -2048, 2048 );
		var dx = Math.Clamp( Read( args[2] ), -2048, 2048 ) - x;
		var dy = Math.Clamp( Read( args[3] ), -2048, 2048 ) - y;
		var h = Math.Clamp( Read( args[4] ), 0, 24 );
		var color = args[5].Text;
		if ( !SBGuiCss.Allowed( "color", color ) ) throw new Exception( "Invalid line color." );
		var length = Math.Min( 4096, Math.Sqrt( dx * dx + dy * dy ) );
		Paint( "position:absolute;left:" + N( x + (dx - length) / 2 ) + "px;top:" + N( y + (dy - h) / 2 )
			+ "px;width:" + N( length ) + "px;height:" + N( h ) + "px;background-color:" + color
			+ ";transform:rotate(" + N( Math.Atan2( dy, dx ) * 180 / Math.PI ) + "deg)", "", null, 0 );
	}

	public string Animation( double now )
	{
		if ( Frames is null ) return Style;
		var step = Math.Clamp( (now - Start) / Seconds, 0.0, 1.0 );
		return Frames[(int)(step * (Frames.Length - 1))];
	}

	public void Update( List<SBValue> args, Dictionary<string, SBValue> named )
	{
		Children = 0;
		Inline = null;
		Hidden = Missing = Combined = false;
		RankInk = "";
		Tint = -1;
		Grip = "";
		Resize = false;
		Drag = named.ContainsKey( "drag" ) ? named["drag"].Text : "";
		if ( Drag != "" && Drag != "move" && Drag != "resize" ) throw new Exception( "Unknown GUI grip." );
		Bottom = named.ContainsKey( "bottom" ) && named["bottom"].Text == "true";
		Hint = named.ContainsKey( "placeholder" ) ? SBChatText.Clean( named["placeholder"].Text, 128 ) : "";
		var columns = named.ContainsKey( "columns" ) ? SuperuserArgumentParser.ReadInteger( named["columns"].Text ) : 2;
		if ( columns < 1 || columns > 12 ) throw new Exception( "Use 1–12 grid columns." );
		Columns = (int)columns;
		switch ( Kind )
		{
			case "gui.region":
				Text = args[0].Text;
				Hint = args.Count > 1 ? args[1].Text : "";
				break;
			case "gui.field":
				Field = args[1].Text;
				Caption = args[2].Text;
				Text = args[3].Text;
				Hint = named.ContainsKey( "hint" ) ? named["hint"].Text : "";
				Low = named.ContainsKey( "min" ) ? Read( named["min"] ) : -1000000;
				High = named.ContainsKey( "max" ) ? Read( named["max"] ) : 1000000;
				var choices = named.ContainsKey( "options" ) ? named["options"].Text : "";
				if ( _options != choices )
				{
					_options = choices;
					Choices = choices == "" || choices.Length > 2048 ? null : choices.Split( ',' );
				}
				break;
			case "gui.chatPreview":
				Text = args[1].Text;
				Hint = args.Count > 2 ? args[2].Text : "conversation";
				break;
			case "gui.styled":
				Text = SBChatText.Clean( args[0].Text, 512 );
				Hint = named.ContainsKey( "ink" ) ? named["ink"].Text : "";
				break;
			case "gui.line": Line( args ); break;
			case "gui.segments":
				Value = Math.Clamp( Read( args[0] ), 0, 1 );
				Columns = (int)Math.Clamp( Read( args[1] ), 2, 24 );
				break;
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
