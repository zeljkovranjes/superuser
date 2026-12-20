/// <summary>The server settings and rank editors use the same installed choices and accept typed entries.
/// Changes are submitted through the existing host-validated settings command.</summary>
public sealed class SuperuserGameplayPicker : SuperuserListPicker
{
	public override bool Handles( string key ) => key == SuperuserGameplaySettings.WeaponsAllowed || key == SuperuserGameplaySettings.WeaponsDenied
		|| key == SuperuserGameplaySettings.ToolsAllowed || key == SuperuserGameplaySettings.ToolsDenied || key == SuperuserGameplaySettings.Loadout;

	public override bool RankChoices( string key, string query, List<string> values, List<string> titles )
	{
		var tools = key == SuperuserGameplaySettings.ToolsAllowed || key == SuperuserGameplaySettings.ToolsDenied;
		var catalog = new SuperuserGameplayCatalog( tools );
		if ( key == SuperuserGameplaySettings.Loadout && "none".Contains( query ) )
		{
			values.Add( "none" );
			titles.Add( SuperuserLocale.Text( "No starting weapons" ) );
		}
		foreach ( var id in catalog.Keys )
		{
			if ( key == SuperuserGameplaySettings.Loadout && catalog.PathFor( id ) is null ) continue;
			var title = catalog.Title( id );
			if ( query != "" && !id.Contains( query ) && !title.ToLowerInvariant().Contains( query ) ) continue;
			values.Add( id );
			titles.Add( title );
		}
		return true;
	}

	public override void Open( Sandbox.UI.Panel owner, string key )
	{
		var data = SuperuserMenuSections.Data( owner );
		var setting = SuperuserRanksGameplay.Find( data, key );
		if ( setting is null ) return;
		var original = setting.Value;
		var modal = SuperuserModal.Open( owner, "m", SuperuserLocale.Text( setting.Title ), SuperuserLocale.Text( "Server" ) );
		modal.StyleSheet.Load( "Code/UI/Ranks/SuperuserRanks.scss" );
		modal.Body.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( setting.Description ) ) ).AddClass( "modal-text" );
		var tools = key == SuperuserGameplaySettings.ToolsAllowed || key == SuperuserGameplaySettings.ToolsDenied;
		var source = tools ? "Suggestions use tool modes installed on this client. You can also enter a tool ID."
			: "Suggestions use weapons available on this client. The server checks the IDs you enter.";
		modal.Body.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( source ) ) ).AddClass( "modal-text" );
		var list = modal.Body.AddChild( new SuperuserRanksList( key, original ) );
		var problem = modal.Body.AddChild( new Sandbox.UI.Label( "" ) );
		problem.AddClass( "ranks-problem" );
		System.Action cancel = modal.Close;
		modal.AddAction( SuperuserLocale.Text( "Cancel" ), "ghost", cancel );
		System.Action save = () =>
		{
			if ( !list.FinishEntry() ) return;
			var current = SuperuserRanksGameplay.Find( data, key );
			if ( current is null || current.Value != original )
			{
				problem.Text = SuperuserLocale.Text( "This rule or your access changed. Reopen the rule before editing." );
				return;
			}
			var value = list.Value;
			if ( value.Length > SuperuserTokenizer.MaximumTokenLength )
			{
				problem.Text = SuperuserLocale.Text( "This list is too long for one command. Remove some entries before saving." );
				return;
			}
			if ( value == original || SuperuserMenuSections.Change( list, "set " + key + " " + SuperuserMenuLines.Quote( value ), "", "" ) != 0 ) modal.Close();
		};
		modal.AddAction( SuperuserLocale.Text( "Save" ), "primary", save );
	}
}
