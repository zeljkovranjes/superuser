/// <summary>One viewer, one applied rank snapshot. Never infer staff status from online presence or a group name.</summary>
public sealed class SuperuserReportAccess
{
	SuperuserRankResolver _resolver;
	string _actor;
	Func<string, bool> _staff;
	bool _defaultChecked;
	bool _defaultStaff;
	bool _owner;
	bool _handle;
	public bool CanRead { get; private set; }

	public SuperuserReportAccess( SuperuserRankResolver resolver, string actor, Func<string, bool> staff )
	{
		_resolver = resolver;
		_actor = actor;
		_staff = staff;
		CanRead = resolver.Explain( actor, SuperuserPermissions.ReportsRead ).IsAllowed;
		_owner = CanRead && resolver.MayEditRanks( actor ).IsAllowed;
		_handle = CanRead && resolver.Explain( actor, SuperuserPermissions.ReportsHandle ).IsAllowed;
	}

	// As in the offline player list, check common player grants once, not once per unranked Steam ID.
	public bool Staff( string id )
	{
		if ( _resolver.Testing( id ) ) return true;
		if ( !_resolver.UsesDefaultPermissions( id ) ) return _staff( id );
		if ( !_defaultChecked )
		{
			_defaultStaff = _staff( id );
			_defaultChecked = true;
		}
		return _defaultStaff;
	}

	public bool Visible( SuperuserReport report )
	{
		return report is not null && VisiblePair( report.Reporter, report.Target );
	}

	bool VisiblePair( string reporter, string target )
	{
		if ( !CanRead ) return false;
		return _owner || (target != _actor && !StaffPair( reporter, target ));
	}

	bool StaffPair( string reporter, string target ) => Staff( target ) && Staff( reporter );

	// Ordinary players get the outcome of their filing without needing access to the staff queue.
	public bool NotifyReporter( SuperuserReport report )
		=> report.Reporter == _actor && (_owner || !StaffPair( report.Reporter, report.Target ));

	// Archived /reports answers may contain a whole queue. A staff-targeted action doesn't identify
	// the original reporter reliably either. Never infer visibility from the handler's rank or parse prose.
	public bool AuditVisible( string command, string actor, string target )
	{
		if ( command != "report" && command != "reports" ) return true;
		if ( _owner ) return true;
		if ( !CanRead || target == "" || target == _actor ) return false;
		return command == "report" ? VisiblePair( actor, target ) : !Staff( target );
	}

	public bool CanHandle( SuperuserReport report )
	{
		if ( !_handle || !Visible( report ) ) return false;
		// Only ticket management gets the owner exception. Punishments still go through MayAct themselves.
		if ( _owner ) return true;
		if ( report.Reporter == _actor ) return false;
		return !Staff( report.Target ) || _resolver.MayAct( _actor, SuperuserPermissions.ReportsHandle, report.Target ).IsAllowed;
	}

	/// <summary>All three commands authorize against the live viewer before a change can reach the journal.</summary>
	public SuperuserJournalChange Action( SuperuserReport report, string verb, string note, long now )
	{
		if ( !CanHandle( report ) || !report.IsOpen ) return null;
		if ( verb == "claim" ) return SuperuserJournalChange.Report( SuperuserReportChanges.Claim( report.Id, _actor, now ) );
		if ( verb != "handle" && verb != "dismiss" ) return null;
		var next = verb == "handle" ? SuperuserReportState.Handled : SuperuserReportState.Dismissed;
		return SuperuserJournalChange.Report( SuperuserReportChanges.Close( report.Id, _actor, next, now, note ) );
	}
}
