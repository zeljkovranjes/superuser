/// <summary>
/// What addons are told about, in order, once the change is in force. Collected from the journal's changes, so a ban
/// made by a command, a module, a warning rule or a rollback all arrive the same way. Delivered with the next tick,
/// never from inside the change: an addon that reacts with another action can't run in the middle of the first one.
/// </summary>
public sealed class SuperuserAddonNews
{
	public const int Maximum = 1024;

	public List<string> Kinds = new List<string>();
	public List<object> Items = new List<object>();

	/// <summary>For each item, the addon that caused it ("" for anyone else): it isn't told of its own doing, or it could answer itself for ever.</summary>
	public List<string> Origins = new List<string>();

	/// <summary>The addon whose action is running.</summary>
	public string Origin = "";

	/// <summary>Kinds: punishment, lifted, report (their own objects), rank, setting, vanished, visible (a key or Steam ID), spike, and ran (the call itself).</summary>
	public void Add( string kind, object item )
	{
		if ( item is null || Kinds.Count >= Maximum ) return;
		Kinds.Add( kind );
		Items.Add( item );
		Origins.Add( Origin );
	}

	public void Record( SuperuserModerationRecord record, bool lifted, long now )
	{
		if ( record is not null ) Add( lifted ? "lifted" : "punishment", new SuperuserPunishment( record, now ) );
	}

	/// <summary>A change that was just applied to <paramref name="data"/>.</summary>
	public void Read( SuperuserJournalChange change, SuperuserData data, long now ) => change.Tell( this, data, now );

	public void Clear()
	{
		Kinds.Clear();
		Items.Clear();
		Origins.Clear();
	}
}
