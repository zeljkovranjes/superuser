public sealed class SuCalRuntime
{
	public object Deferred( object x ) => x.RuntimeProperty; // expect SCR_UNCHECKED
}
