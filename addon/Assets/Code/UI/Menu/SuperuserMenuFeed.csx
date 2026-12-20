/// <summary>
/// Fills a menu's <see cref="SuperuserMenuData"/>. Members name only engine types for Breen inheritance.
/// </summary>
public class SuperuserMenuFeed
{

	/// <summary>
	/// Once a frame on every machine with a menu object, admin or not, built or not: take in news from the host, send
	/// the data's new requests and answer them (<see cref="SuperuserMenuData.Answer"/>). Keep it cheap.
	/// </summary>
	public virtual void Update( object data )
	{
	}
}
