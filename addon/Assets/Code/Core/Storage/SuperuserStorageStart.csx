/// <summary>Keep unchecked joins out while storage is briefly unavailable. After the grace period leave
/// the game playable, but never create a substitute database; a later successful open resumes enforcement.</summary>
public sealed class SuperuserStorageStart
{
	double _deadline;
	double _due;
	bool _retrying;
	bool _offline;
	public string Error { get; private set; }

	public bool Due( double now ) => now >= _due;

	public string Refusal( bool host ) => !host && _retrying && !_offline ? "The server is still starting. Try again in a moment." : null;

	public SuperuserStore Open( double now, Func<SuperuserStore> open )
	{
		Error = null;
		try
		{
			var store = open();
			_offline = false;
			return store;
		}
		catch ( Exception e )
		{
			if ( !_retrying ) _deadline = now + 30.0;
			_retrying = true;
			if ( !_offline && now >= _deadline )
			{
				_offline = true;
				Error = "Superuser is off: storage could not open. " + e.Message + " Check access to superuser/store.db and its backup and log, or restore a matching backup. Retrying every minute.";
			}
			_due = _offline ? now + 60.0 : Math.Min( now + 2.0, _deadline );
			return null;
		}
	}
}
