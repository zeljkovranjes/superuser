/// <summary>Display-only arithmetic over semantic keys. Never parse or execute a script while dragging a control.</summary>
public sealed class SBStatMetric
{
	Sandbox.UI.Label _value;
	string[] _tokens;
	double[] _defaults;
	double[] _stack;
	string _unit;
	double _shown = double.NaN;

	public SBStatMetric( SuperuserMetricStrip strip, string label, string expression )
	{
		_unit = label.EndsWith( " (s)" ) ? "s" : "";
		if ( _unit != "" ) label = label.Substring( 0, label.Length - 4 );
		_value = new Sandbox.UI.Label( "—", "no-clip-tip" );
		var cell = strip.AddMetric( label, _value );
		SBRegistryRow.SetPlain( cell.GetChild( 0, false ).GetChild( 0, false ) as Sandbox.UI.Label, label );
		_tokens = expression.Split( ' ' );
		_stack = new double[_tokens.Length];
		_defaults = new double[_tokens.Length];
		for ( int i = 0; i < _tokens.Length; i++ )
		{
			var token = _tokens[i];
			var colon = token.IndexOf( ':' );
			var number = colon < 0 ? token : token.Substring( colon + 1 );
			_defaults[i] = SuperuserArgumentParser.IsNumber( number ) ? SuperuserArgumentParser.ReadNumber( number ) : double.NaN;
			if ( colon >= 0 ) _tokens[i] = token.Substring( 0, colon );
		}
	}

	// Missing operands propagate through arithmetic. Only an explicit :fallback or 'or' can supply a value.
	double Evaluate( Dictionary<string, double> values )
	{
		var count = 0;
		for ( int i = 0; i < _tokens.Length; i++ )
		{
			var token = _tokens[i];
			if ( token == "" ) continue;
			if ( token == "ceil" )
			{
				if ( count == 0 ) return double.NaN;
				_stack[count - 1] = Math.Ceiling( _stack[count - 1] );
				continue;
			}
			if ( token != "+" && token != "-" && token != "*" && token != "/" && token != "min" && token != "max" && token != "or" )
			{
				_stack[count++] = values.ContainsKey( token ) ? values[token] : _defaults[i];
				continue;
			}
			if ( count < 2 ) return double.NaN;
			var b = _stack[--count];
			var a = _stack[count - 1];
			double result;
			if ( token == "or" ) result = double.IsFinite( a ) && a != 0 ? a : b;
			else if ( token == "+" ) result = a + b;
			else if ( token == "-" ) result = a - b;
			else if ( token == "*" ) result = a * b;
			else if ( token == "/" ) result = b == 0 ? double.NaN : a / b;
			else result = token == "min" ? Math.Min( a, b ) : Math.Max( a, b );
			_stack[count - 1] = double.IsFinite( result ) ? result : double.NaN;
		}
		return count == 1 ? _stack[0] : double.NaN;
	}

	public void Update( Dictionary<string, double> values )
	{
		var result = Evaluate( values );
		if ( double.IsFinite( result ) ) result = Math.Round( result, _unit == "" ? 2 : 3 );
		if ( result == _shown || !double.IsFinite( result ) && !double.IsFinite( _shown ) ) return;
		_shown = result;
		_value.Text = double.IsFinite( result ) ? SuperuserArgumentParser.Format( result ) + _unit : "—";
	}
}
