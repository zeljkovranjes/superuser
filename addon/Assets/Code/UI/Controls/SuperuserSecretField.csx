/// <summary>
/// A one-line text field for a secret (an access key): while hidden it shows a dot for each character and keeps the
/// text itself only in <see cref="Secret"/>, so neither its label nor a copy (Ctrl+C gives dots) holds it. Typing,
/// pasting, Backspace, Delete and replacing a selection are the engine's own: after each edit the field takes the new
/// characters (the only ones that aren't dots, just before the caret) into the secret and shows dots again. Undo is
/// off while hidden (its history would hold the typed characters). <see cref="Reveal"/> shows the text as it is.
/// Same look as a <c>superuser-field</c>.
/// </summary>
public sealed class SuperuserSecretField : SuperuserEntry
{
	const char Dot = '•';
	const int MostLength = 128;

	string _secret = "";
	bool _revealed;
	int _visible;
	float _started;

	public SuperuserSecretField()
	{
		AddClass( "superuser-field" );
		AddClass( "superuser-secret" );
		MaxLength = MostLength;
		AllowEmojiReplace = false;
	}

	/// <summary>The text typed, whether it is shown or hidden.</summary>
	public string Secret => _secret;

	/// <summary>Whether the text is shown as it is (else as dots).</summary>
	public bool IsRevealed => _revealed;

	/// <summary>Shows the text as it is (true) or as dots (false).</summary>
	public void Reveal( bool revealed )
	{
		if ( revealed == _revealed ) return;
		// The eye owns focus during a reveal. Never read a partly masked display back as the key.
		_revealed = revealed;
		_visible = 0;
		_started = RealTime.Now;
		if ( revealed ) Advance();
		else
		{
			Text = Dots( _secret.Length );
			CaretPosition = _secret.Length;
			ClearUndoHistory();
		}
	}

	public void Advance()
	{
		if ( !_revealed || _visible >= _secret.Length ) return;
		var next = SuperuserMotion.Calm( this ) ? _secret.Length : Math.Min( _secret.Length, 1 + (int)((RealTime.Now - _started) / 0.016f) );
		if ( next <= _visible ) return;
		_visible = next;
		Text = _secret.Substring( 0, next ) + Dots( _secret.Length - next );
		CaretPosition = 0;
		ClearUndoHistory();
	}

	/// <summary>Replaces the key (cut to 128 characters). A hold can only reveal the previous key.</summary>
	public void Fill( string secret )
	{
		var text = secret ?? "";
		if ( text.Length > MostLength ) text = text.Substring( 0, MostLength );
		_revealed = false;
		_secret = text;
		Text = Dots( text.Length );
		CaretPosition = text.Length;
		ClearUndoHistory();
	}

	/// <summary>Empties it: the secret is gone from the field and its history.</summary>
	public void Forget()
	{
		_revealed = false;
		_secret = "";
		Text = "";
		CaretPosition = 0;
		ClearUndoHistory();
	}

	public override void OnValueChanged()
	{
		if ( !_revealed ) Take();
		base.OnValueChanged();
	}

	// The engine just edited the dots: the characters it inserted end at the caret, and whatever the edit removed sat
	// where they start, so the secret changes the same way and the field shows only dots again.
	void Take()
	{
		var shown = Text ?? "";
		var caret = Math.Clamp( CaretPosition, 0, shown.Length );
		var typed = 0;
		while ( typed < caret && shown[caret - 1 - typed] != Dot ) typed++;
		var start = caret - typed;
		var removed = _secret.Length - (shown.Length - typed);
		if ( removed < 0 || start + removed > _secret.Length )
		{
			// Not an edit of the dots (nothing the engine's keys make): start over rather than guess
			Forget();
			return;
		}
		_secret = _secret.Substring( 0, start ) + shown.Substring( start, typed ) + _secret.Substring( start + removed );
		Text = Dots( _secret.Length );
		CaretPosition = start + typed;
		ClearUndoHistory();
	}

	static string Dots( int count )
	{
		return "".PadRight( count, Dot );
	}
}
