/// <summary>
/// A whole-number stepper: − and + beside a field holding the number. The buttons step by one and stop at
/// <see cref="Min"/> and <see cref="Max"/>; a number typed in the field is taken on Enter or when the field loses focus,
/// kept within the bounds, and anything that isn't a whole number puts the last value back. <see cref="Changed"/>
/// gets every new value.
/// </summary>
public sealed class SuperuserStepper : Sandbox.UI.Panel
{
	const int MostDigits = 12;
	// Below anything 12 digits can spell
	const long NotANumber = -9000000000000000000L;

	SuperuserButton _less;
	SuperuserButton _more;
	SuperuserTextField _field;

	public long Min { get; set; }
	public long Max { get; set; } = 100;
	public long Value { get; private set; }

	/// <summary>The value a reset goes back to.</summary>
	public long Default { get; set; }

	/// <summary>Called with each new value the admin picks (not for <see cref="Set"/> without notify).</summary>
	public System.Action<long> Changed { get; set; }

	public SuperuserStepper()
	{
		AddClass( "superuser-stepper" );
		System.Action less = StepDown;
		System.Action more = StepUp;
		_less = AddChild( new SuperuserButton( "−", "ghost stepper-sign", less ) );
		_field = AddChild( new SuperuserTextField() );
		_field.AddClass( "superuser-field" );
		_field.AddClass( "stepper-field" );
		_field.MaxLength = MostDigits + 1;
		System.Func<string, bool> keys = Key;
		_field.Keys = keys;
		System.Action commit = Take;
		_field.AddEventListener( "onblur", commit );
		_more = AddChild( new SuperuserButton( "+", "ghost stepper-sign", more ) );
		Show();
	}

	/// <summary>Shows <paramref name="value"/> (kept within the bounds); <paramref name="notify"/> calls <see cref="Changed"/> when it differs.</summary>
	public void Set( long value, bool notify )
	{
		var kept = Math.Clamp( value, Min, Math.Max( Min, Max ) );
		var differs = kept != Value;
		Value = kept;
		Show();
		var changed = Changed;
		if ( notify && differs && changed is not null ) changed( kept );
	}

	void StepDown()
	{
		Set( Value - 1, true );
	}

	void StepUp()
	{
		Set( Value + 1, true );
	}

	bool Key( string button )
	{
		if ( button == "enter" || button == "pad_enter" )
		{
			Take();
			return true;
		}
		if ( button == "up" )
		{
			StepUp();
			return true;
		}
		if ( button == "down" )
		{
			StepDown();
			return true;
		}
		return false;
	}

	// The field's text as the new value; not a whole number: the last value comes back
	void Take()
	{
		var number = Parse( _field.Text );
		if ( number == NotANumber )
		{
			Show();
			return;
		}
		Set( number, true );
	}

	void Show()
	{
		var text = Value.ToString();
		if ( _field.Text != text ) _field.Text = text;
		_less.SetEnabled( Value > Min, Value > Min ? "" : SuperuserLocale.Format( "At the lowest: {0}", text, null, null ) );
		_more.SetEnabled( Value < Max, Value < Max ? "" : SuperuserLocale.Format( "At the highest: {0}", text, null, null ) );
		if ( Value > Min ) _less.Tooltip = SuperuserLocale.Text( "Less" );
		if ( Value < Max ) _more.Tooltip = SuperuserLocale.Text( "More" );
	}

	// Digits with an optional leading minus, at most 12 of them; NotANumber for anything else
	static long Parse( string text )
	{
		var value = (text ?? "").Trim();
		var negative = value.StartsWith( "-" );
		if ( negative ) value = value.Substring( 1 );
		if ( value.Length == 0 || value.Length > MostDigits ) return NotANumber;
		long number = 0;
		for ( int i = 0; i < value.Length; i++ )
		{
			var c = value[i];
			if ( c < '0' || c > '9' ) return NotANumber;
			number = number * 10 + (c - '0');
		}
		return negative ? -number : number;
	}
}
