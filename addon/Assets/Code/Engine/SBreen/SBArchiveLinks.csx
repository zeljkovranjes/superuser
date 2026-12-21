/// <summary>Join only the reading viewer's authorized archives from dependents of the event producer.</summary>
public sealed class SBArchiveLinks
{
	public string Id;
	public string Target;
	public string Command;

	public static Dictionary<string, SBArchiveLinks> For( SuperuserHostState state, Connection viewer, string producer, bool linked = false )
	{
		if ( viewer is null ) return null;
		Dictionary<string, SBArchiveLinks> links = null;
		foreach ( var script in state.Modules.Scripts.Active )
		{
			if ( script.Archive is null || script.Failed || !script.Program.Imports.ContainsKey( producer ) ) continue;
			foreach ( var spec in script.Program.Ui )
			{
				if ( spec.Kind != "ui.records" ) continue;
				var table = new SBViewWire { Spec = spec };
				var local = table.Arg( "archive", -1, "" );
				if ( local == "" ) continue;
				if ( linked ) local = table.Arg( "linked", -1, local );
				foreach ( var handler in script.Program.Commands )
				{
					if ( handler.Name != local || handler.ObservationAction != "archive.open" || !script.Enabled( handler.Gate ) ) continue;
					foreach ( var row in script.Archive.List( viewer, handler.Perm ) )
					{
						if ( row.Event == "" ) continue;
						links ??= new Dictionary<string, SBArchiveLinks>();
						if ( !links.ContainsKey( row.Event ) )
							links[row.Event] = new SBArchiveLinks { Id = row.Id, Target = row.Target, Command = handler.QualifiedName };
					}
				}
			}
		}
		return links;
	}
}
