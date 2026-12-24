/// <summary>Evaluated by the page even when this branch is hidden. Visibility is never a permission gate.</summary>
public sealed class SBPanelCondition : Sandbox.UI.Panel
{
	SBPage _page;
	SBViewWire _node;
	string _bind;
	string _last;
	bool _valid = true;
	Sandbox.UI.Label _reading;
	Sandbox.UI.Panel _fill;
	float _next;

	public void Build( SBPage page, SBViewWire node )
	{
		_page = page;
		_node = node;
		_bind = node.Arg( "bind", -1, "" );
		AddClass( "sb-stack" );
		if ( node.Kind == "ui.live" )
		{
			_reading = new Sandbox.UI.Label( "" );
			_reading.Tokenize = false;
			_reading.IsRich = false;
			AddChild( new SuperuserMetricStrip() ).AddMetric( node.Label, _reading );
		}
		else if ( node.Kind == "ui.progress" )
		{
			var head = SuperuserSectionHeader.Add( this, node.Label );
			_reading = head.AddChild( new Sandbox.UI.Label( "", "sb-field-label" ) );
			var track = AddChild<Sandbox.UI.Panel>( "sb-progress-track" );
			_fill = track.AddChild<Sandbox.UI.Panel>( "sb-progress-fill " + SBPanelControls.Tone( node ) );
		}
		else if ( node.Kind == "ui.validation" ) AddChild( new Sandbox.UI.Label( node.Spec.Args["message"], "sb-panel-error" ) );
		UpdateValue();
	}

	public bool Omitted() => _node.Kind == "ui.when" && _page.PanelValue( _bind ) != _node.Spec.Args["equals"];

	public bool UpdateValue()
	{
		var kind = _node.Kind;
		if ( kind == "ui.live" )
		{
			if ( _last is not null && RealTime.Now < _next ) return true;
			_next = RealTime.Now + 0.25f;
			var text = _page.PanelReading( _node.Module, _node.Arg( "scope", -1, "server" ), _node.Spec.Args["field"] );
			if ( text == _last ) return true;
			_last = text;
			_reading.Text = SBChatText.Clean( text, SBDataField.MaximumText );
			_page.SetPanelValue( _bind, _reading.Text );
			return true;
		}
		var raw = _bind == "" ? _node.Spec.Args["value"] : _page.PanelValue( _bind );
		if ( raw == _last ) return _valid;
		_last = raw;
		if ( kind == "ui.when" ) SetClass( "hidden", raw != _node.Spec.Args["equals"] );
		else if ( kind == "ui.validation" )
		{
			_valid = SBPanelRules.Valid( _node, raw );
			SetClass( "hidden", _valid );
		}
		else
		{
			var maximum = _node.Arg( "maximum", -1, "100" );
			var max = SuperuserArgumentParser.ReadNumber( maximum );
			var value = SBPanelRules.Numeric( raw ) ? Math.Clamp( SuperuserArgumentParser.ReadNumber( raw ), 0.0, max ) : 0.0;
			_reading.Text = SuperuserArgumentParser.Format( value ) + " / " + maximum;
			_fill.Style.Width = Sandbox.UI.Length.Percent( (float)(100.0 * value / max) );
		}
		return _valid;
	}
}
