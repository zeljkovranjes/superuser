/// <summary>One text run keeps a clipped setting change readable as a whole on hover.</summary>
public sealed class SuperuserLogsDetails : Sandbox.UI.Panel
{
	static readonly Sandbox.UI.Styles Before = new Sandbox.UI.Styles { FontColor = new Color( 1f, 0.55f, 0.55f ), TextDecorationLine = Sandbox.UI.TextDecoration.LineThrough };
	static readonly Sandbox.UI.Styles After = new Sandbox.UI.Styles { FontColor = new Color( 0.42f, 0.85f, 0.58f ) };
	Sandbox.UI.Label _line;
	string _text;
	bool _setting;
	public bool Structured { get; private set; }

	public SuperuserLogsDetails()
	{
		AddClass( "logs-description" );
		_line = AddChild( new Sandbox.UI.Label( "", "description-plain" ) );
		_line.Tokenize = false;
	}

	public void Bind( string text, bool setting )
	{
		if ( _text == text && _setting == setting ) return;
		_text = text;
		_setting = setting;
		if ( Structured ) _line.ClearStyleSpans();
		var diff = setting ? SuperuserLogSettingDiff.Read( text ) : null;
		Structured = diff is not null;
		if ( !Structured )
		{
			_line.Text = text;
			return;
		}
		var start = diff.Key.Length + 2;
		var end = start + diff.Old.Length;
		_line.Text = diff.Key + ": " + diff.Old + " → " + diff.Value;
		_line.SetStyleSpan( start, end, Before );
		_line.SetStyleSpan( end + 3, _line.Text.Length, After );
	}
}
