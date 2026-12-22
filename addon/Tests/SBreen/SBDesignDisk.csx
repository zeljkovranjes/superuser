/// <summary>Interrupt either the journal or the A/B file, at its write or at read-back.</summary>
public sealed class SBDesignDisk : SuperuserStore
{
	public SuperuserMemoryStore Store = new SuperuserMemoryStore();
	public string Interrupt = "";
	string _verify;

	public override string Read( string path )
	{
		if ( path != _verify ) return Store.Read( path );
		_verify = null;
		return null;
	}

	public override string Write( string path, string text )
	{
		var stage = path.StartsWith( SuperuserJournal.Folder + "/" ) ? "journal" : "copy";
		if ( Interrupt == stage + " read" ) _verify = path;
		Store.CutWrites = Interrupt == stage + " write";
		return Store.Write( path, text );
	}

	public override bool Delete( string path ) => Store.Delete( path );
	public override List<string> Files( string path ) => Store.Files( path );
	public override List<string> Folders( string path ) => Store.Folders( path );
	public override bool DeleteFolder( string path ) => Store.DeleteFolder( path );
}
