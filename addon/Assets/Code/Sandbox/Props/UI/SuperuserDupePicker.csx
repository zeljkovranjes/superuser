/// <summary>The dupe lists open their own window: Steam's catalog isn't a local list <see cref="SuperuserAssetPickerModal"/> could show.</summary>
public sealed class SuperuserDupePicker : SuperuserListPicker
{
	public override bool Handles( string key ) => SuperuserDupePolicy.IsList( key );

	public override void Open( Sandbox.UI.Panel owner, string key ) => SuperuserDupeBrowser.Open( owner, key );
}
