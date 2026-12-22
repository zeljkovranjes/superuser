/// <summary>Editor-only snapshots and deltas. The public projection is built independently by SBDesignPublication.</summary>
public sealed class SBDesignWire
{
	public const int Maximum = (SBDesignBook.MaxSaved + 2) * (SBDesign.Maximum + 320) + 1024;
	SBDesignBook _book;
	string _provider;
	SBDesignEdit _edit;

	public SBDesignWire( SBDesignBook book, string provider, SBDesignEdit edit )
	{
		_book = book;
		_provider = provider;
		_edit = edit;
	}

	public string Editor( bool authorized )
	{
		if ( !authorized ) return null;
		var packet = new JsonObject();
		packet["op"] = JsonValue.Create( _edit?.Op ?? "list" );
		packet["revision"] = JsonValue.Create( _book.Revision );
		packet["used"] = JsonValue.Create( _book.Used );
		packet["maximum"] = JsonValue.Create( _book.Maximum );
		packet["provider"] = JsonValue.Create( _provider );
		if ( _edit is null )
		{
			packet["names"] = SuperuserJson.TextArray( new List<string>( _book.Saved.Keys ) );
			var text = new StringBuilder();
			text.Append( packet.ToJsonString() );
			foreach ( var value in _book.Saved.Values ) text.Append( "\n" ).Append( value.Export() );
			return text.ToString();
		}
		else
		{
			packet["id"] = JsonValue.Create( _edit.Id );
			packet["name"] = JsonValue.Create( _edit.Name );
			packet["previous"] = JsonValue.Create( _edit.Previous );
			if ( _edit.Op == "save" || _book.Schema.Shared && _edit.ReplacesSaved && _book.Saved.ContainsKey( _edit.Name ) )
			{
				packet["copy"] = JsonValue.Create( true );
				return packet.ToJsonString() + "\n" + _book.Saved[_edit.Name].Export();
			}
		}
		return packet.ToJsonString();
	}

	public const string Closed = "{\"op\":\"closed\"}";
	public static string Grant( bool canForget ) => canForget ? "{\"op\":\"grant\",\"forget\":true}" : "{\"op\":\"grant\",\"forget\":false}";

	public static string Provider( string provider )
	{
		var packet = new JsonObject();
		packet["op"] = JsonValue.Create( "provider" );
		packet["provider"] = JsonValue.Create( provider );
		return packet.ToJsonString();
	}

	public static string Error( string message )
	{
		var packet = new JsonObject();
		packet["op"] = JsonValue.Create( "error" );
		packet["message"] = JsonValue.Create( SBChatText.Clean( message, 240 ) );
		return packet.ToJsonString();
	}
}
