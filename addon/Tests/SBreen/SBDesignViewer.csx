/// <summary>A real client reassembler behind the same queue cursor as a connection.</summary>
public sealed class SBDesignViewer
{
	public SBDesignSession Session;
	public SBDesignLane Lane;
	public int Frame, Bytes, Total, Complete;
	public bool Allowed = true;
	public bool Editor;
	public string Problem = "";
	int _next;
	string _tag;

	public SBDesignViewer( SBDesignSchema schema )
	{
		Session = new SBDesignSession( schema );
		Lane = new SBDesignLane { Player = Guid.NewGuid(), Version = Guid.NewGuid() };
		Lane.Allowed = editor => Allowed && (!editor || Editor);
		Lane.Send = message => Piece( message );
	}

	void Piece( SBDesignMessage message )
	{
		Frame += message.Parts[message.Index].Length;
		Total++;
		var part = message.Parts[message.Index];
		if ( message.Index == 0 ) { _next = 0; _tag = part.Substring( 0, 32 ); }
		if ( _next != message.Index || !part.StartsWith( _tag ) || part.Length > 6032 ) Problem = "Unordered, mixed or oversized delivery.";
		_next++;
		var before = Session.Active;
		Session.Part( message.Index, message.Parts.Count, part );
		if ( _next == message.Parts.Count ) Complete++;
		else if ( Session.Active != before ) Problem = "A partial message changed the active document.";
	}
}
