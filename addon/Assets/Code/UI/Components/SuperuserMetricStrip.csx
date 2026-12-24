/// <summary>Equal-width labelled metrics. The caller supplies a label or live number, and owns its update cadence.</summary>
public sealed class SuperuserMetricStrip : Sandbox.UI.Panel
{
	public SuperuserMetricStrip() { AddClass( "metric-strip" ); }

	public Sandbox.UI.Panel AddMetric( string name, Sandbox.UI.Label value )
	{
		var cell = AddChild<Sandbox.UI.Panel>( "metric-cell" );
		SuperuserSectionHeader.Add( cell, name );
		cell.AddChild( value );
		SuperuserText.Clip( value ).AddClass( "metric-value" );
		return cell;
	}
}
