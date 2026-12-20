/// <summary>One pooled Details cell. Only a successful setting command can be shown as a trusted change.</summary>
public sealed class SuperuserLogsDetails : Sandbox.UI.Panel
{
	Sandbox.UI.Label _plain;
	Sandbox.UI.Label _key;
	Sandbox.UI.Label _before;
	Sandbox.UI.Label _after;
	Sandbox.UI.Panel _pieces;
	string _text;
	bool _setting;
	public bool Structured { get; private set; }

	public SuperuserLogsDetails()
	{
		AddClass( "logs-description" );
		_plain = AddChild( new Sandbox.UI.Label( "", "description-plain" ) );
	}

	public void Bind( string text, bool setting )
	{
		if ( _text == text && _setting == setting ) return;
		_text = text;
		_setting = setting;
		var diff = setting ? SuperuserLogSettingDiff.Read( text ) : null;
		Structured = diff is not null;
		_plain.SetClass( "hidden", Structured );
		if ( _pieces is not null ) _pieces.SetClass( "hidden", !Structured );
		if ( !Structured )
		{
			_plain.Text = text;
			return;
		}
		if ( _pieces is null )
		{
			_pieces = AddChild<Sandbox.UI.Panel>( "setting-diff" );
			_key = _pieces.AddChild( new Sandbox.UI.Label( "", "diff-key" ) );
			var struck = _pieces.AddChild<Sandbox.UI.Panel>( "diff-old" );
			_before = SuperuserText.Clip( struck.AddChild( new Sandbox.UI.Label( "" ) ) );
			struck.AddChild<Sandbox.UI.Panel>( "diff-strike" );
			var inspector = HasClass( "event-setting" );
			var separator = _pieces.AddChild( new Sandbox.UI.Label( inspector ? "/" : "→", "diff-arrow" ) );
			_after = _pieces.AddChild( new Sandbox.UI.Label( "", "diff-new" ) );
			if ( inspector )
			{
				_pieces.SetChildIndex( _after, 1 );
				_pieces.SetChildIndex( separator, 2 );
			}
		}
		_key.Text = diff.Key;
		_before.Text = diff.Old;
		_after.Text = diff.Value;
	}
}
