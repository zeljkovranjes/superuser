/// <summary>
/// Who may run a storage action. Every action needs an owner or the console (the existing storage rule); the remote
/// storage actions also need <see cref="SuperuserPermissions.StorageRemote"/>, which the resolver allows to owners and
/// the console only, whatever a rank or a direct entry says.
/// </summary>
public static class SuperuserRemoteAccess
{
	/// <summary>True for an action of remote storage (remote, connect, upload, restore, disconnect, retry).</summary>
	public static bool IsRemote( string action )
	{
		return action == "remote" || action == "connect" || action == "upload" || action == "restore" || action == "disconnect" || action == "retry";
	}

	/// <summary>Why <paramref name="actor"/> may not run this storage action, in a sentence; null when they may.</summary>
	public static string Refusal( SuperuserRankResolver resolver, string actor, string action )
	{
		if ( !resolver.MayEditRanks( actor ).IsAllowed ) return "Only owners manage storage.";
		if ( !IsRemote( action ) ) return null;
		var remote = resolver.Explain( actor, SuperuserPermissions.StorageRemote );
		return remote.IsAllowed ? null : remote.Reason;
	}
}
