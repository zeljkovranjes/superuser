/// <summary>Only the current provider can withdraw its registration. Availability is never cached.</summary>
public sealed class SBAddonRegistry
{
	Dictionary<string, object> _owners = new Dictionary<string, object>();
	Dictionary<string, System.Func<bool>> _probes = new Dictionary<string, System.Func<bool>>();
	public IEnumerable<string> Idents => _owners.Keys;

	public void Register( string ident, object provider, System.Func<bool> active )
	{
		if ( !SBRequirements.IsIdent( ident ) || provider is null || active is null ) throw new Exception( "An addon needs a valid ident, provider and active check." );
		_owners[ident] = provider;
		_probes[ident] = active;
	}

	public void Unregister( string ident, object provider )
	{
		if ( !Owns( ident, provider ) ) return;
		_owners.Remove( ident );
		_probes.Remove( ident );
	}

	public bool Registered( string ident ) => _owners.ContainsKey( ident );
	public bool Owns( string ident, object provider ) => Registered( ident ) && _owners[ident] == provider;

	public bool IsActive( string ident )
	{
		if ( !_probes.ContainsKey( ident ) ) return false;
		// A provider can disappear while its scripts are unloading. Fail closed at that boundary.
		try { return _probes[ident].Invoke(); }
		catch ( Exception ) { return false; }
	}
}
