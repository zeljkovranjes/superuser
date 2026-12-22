public sealed class SuCalStruct
{
	public bool Initialized() => new Physgun.GrabState().Active;
	public object Invalid() => new Physgun.GrabState( 1 ); // expect SCR_MEMBER // expect SCR_BIND
}
