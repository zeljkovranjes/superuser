public sealed class SuCalStatic
{
	public object Hidden() => Task.CompletedTask; // expect SCR_MEMBER // expect SCR_BIND
	public object Missing() => FileSystem.NoSuchStatic; // expect SCR_MEMBER // expect SCR_BIND
	public object Ok() => FileSystem.Data;
}
