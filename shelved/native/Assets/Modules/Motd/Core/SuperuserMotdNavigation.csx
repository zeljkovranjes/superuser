/// <summary>One native browser prompt per primary click. A page load, timer or fragment jump isn't a click.</summary>
public sealed class SuperuserMotdNavigation
{
	string _source;
	float _until;

	public bool Waiting => _source is not null;

	public void Click( string source, float now )
	{
		_source = SuperuserMotdMarkup.IsAddress( source, false ) ? source : null;
		_until = now + 0.8f;
	}

	// Steam updates WebPanel.Url asynchronously. Consume the first navigation, including rejected targets,
	// so neither the trip back to the message nor a redirect chain can open a second prompt.
	public bool Take( string current, float now )
	{
		if ( _source is null ) return false;
		if ( now > _until )
		{
			_source = null;
			return false;
		}
		if ( current == _source ) return false;
		var from = _source;
		_source = null;
		return SuperuserMotdMarkup.IsAddress( current, false ) && Page( from ) != Page( current );
	}

	static string Page( string url )
	{
		var hash = url.IndexOf( '#' );
		return hash < 0 ? url : url.Substring( 0, hash );
	}
}
