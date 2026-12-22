/// <summary>Final delivery guard. The host's shared authority pass happens before any channel can resume.</summary>
public sealed class SBPublicViewer
{
	public SBPublicRecipient Recipient = new SBPublicRecipient();
	public SBPublicPlayer Viewer;
	public SBGuiGrant Grant;
	public SBInstance Script;
	public SBHub Hub;
	public string Catalog;
	public Guid CatalogLease;
	public double Requested;
	public bool NeedsBaseline;

	public void Send( string packet ) => Deliver( Recipient.Version, packet );

	public void Deliver( Guid version, string packet )
	{
		var player = Viewer.Client;
		if ( Grant.Version != version || Grant.Mask == 0 || Script.Gui.PublicGrant( player.Id ) != Grant
			|| Script.State.FindPlayer( Viewer.Id ) != player || !player.IsActive && !player.IsHost ) return;
		if ( player == Connection.Local ) Hub.ApplyPublic( Script.Program.Id, version, packet );
		else using ( Rpc.FilterInclude( player ) ) Hub.PublicPart( Script.Program.Id, version, packet );
	}
}
