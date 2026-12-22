public sealed class SBFollowStyles
{
	// Scale 26..1024, rotation 1560..4440, foreshortening 4744..5256. Never evict a warm transform.
	Sandbox.UI.Styles[] _styles = new Sandbox.UI.Styles[5257];

	public void Change( Sandbox.UI.Panel panel, string operation, int offset, int value, int divisor )
	{
		var index = offset + value;
		if ( _styles[index] is null )
		{
			_styles[index] = new Sandbox.UI.Styles();
			var number = SuperuserArgumentParser.Format( (double)value / divisor );
			_styles[index].Set( "transform", operation + "(" + number + (operation == "rotate" ? "deg)" : ")") );
		}
		panel.Style.Transform = _styles[index].Transform;
	}
}
