public static class SBChatSurfaceCatalog
{
	public static void Load()
	{
		SBCatalog.Add( "gui.chatPreview", "id:string open:bool sample?:string", "void", "gui.render", "Draw a read-only conversation, roles or media sample from this design. A ui.chatbox in the same module follows its published design, starting with its settings." );
	}
}
