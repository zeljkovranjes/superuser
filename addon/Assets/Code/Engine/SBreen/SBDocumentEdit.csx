public sealed class SBDocumentEdit
{
	string _key;
	string _ticket;
	Connection _sender;
	string _text;
	SuperuserMenuData _data;

	public static int Send( Sandbox.UI.Panel origin, string key, string value )
	{
		var root = SuperuserMenuSections.Root( origin );
		var hub = SBHub.Find();
		if ( root is null || hub is null || value.Length > 1800 ) return 0;
		var id = root.Change( "set " + key + " [document]", "", "" );
		if ( id == 0 ) return 0;
		root.Data.Result( id ).Sent = true;
		hub.Edits._data = root.Data;
		if ( SuperuserHost.IsHostMachine() ) hub.Edits.Save( hub, Connection.Local, id, key, value );
		else hub.EditDocument( id, key, value );
		return id;
	}

	public void Answer( int id, bool ok, string message ) => _data?.Answer( id, ok, message );

	public void Save( SBHub hub, Connection sender, int id, string key, string text )
	{
		if ( sender is null || !SuperuserHost.IsHostMachine() || hub.GameObject.Network.Owner is not null || _ticket is not null
			|| key is null || key.Length > 96 || !SuperuserKey.IsValid( key ) || text is null || text.Length > 1800 ) return;
		var host = SuperuserHost.Find( hub.Scene );
		var state = host?.State;
		if ( state is null || !state.IsReady || state.IsMigrated || !state.SpendRequest( sender ) ) return;
		var definition = state.Settings.Registry.Definition( key );
		var ok = false;
		var message = "Document setting unavailable.";
		if ( definition is not null && definition.Document && definition.Kind == "text" )
		{
			_key = key; _text = text; _sender = sender;
			_ticket = "@document:" + Guid.NewGuid().ToString();
			try
			{
				var result = SuperuserCommandRunner.Run( state, host, sender, "set " + key + " " + _ticket );
				ok = result.Outcome == "success";
				message = ok ? "Document saved." : result.Message;
			}
			finally { _key = null; _text = null; _ticket = null; _sender = null; }
		}
		if ( sender == Connection.Local ) Answer( id, ok, message );
		else using ( Rpc.FilterInclude( sender ) ) hub.DocumentEdited( id, ok, message );
	}

	public static string Take( SuperuserHostState state, Connection sender, string key, string token )
	{
		var hub = SBHub.Find();
		if ( hub is null || SuperuserHost.Find( hub.Scene )?.State != state ) return null;
		var editing = hub.Edits;
		if ( sender is null || editing._sender != sender || editing._key != key || editing._ticket != token ) return null;
		var text = editing._text;
		editing._text = null;
		return text;
	}
}
