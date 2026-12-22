/// <summary>One entry in the owner's inventory. The wire key is never translated or reconstructed from the label.</summary>
public sealed class SuperuserSharedStat
{
	public const string Title = "Shared game stats";
	public string Key, Label, Source, Example, Kind;
	public bool Enabled, Sensitive;
	string _words;

	public bool Editable => Kind == "property" || Kind == "missing" && Enabled;
	public bool Modified => Enabled && Kind != "integration";
	public bool Warn => Sensitive && !Enabled && Kind == "property";

	public SuperuserSharedStat( JsonObject row )
	{
		Key = Field( row, "key", 129 );
		Kind = Field( row, "kind", 11 );
		var name = Field( row, "label", 64 );
		var component = Field( row, "source", 64 );
		var example = Field( row, "example", 64 );
		Enabled = row["enabled"].GetValue<bool>();
		Sensitive = row["sensitive"].GetValue<bool>();
		if ( Key == "" || name == "" || Kind != "property" && Kind != "integration" && Kind != "missing" ) throw new Exception( "Invalid sharing row." );
		Label = SuperuserLocale.Text( name );
		Source = Kind == "integration" ? SuperuserLocale.Text( "Shared by the game. You can't change it here." )
			: SuperuserLocale.Format( "{0} component", component, null, null );
		if ( Kind == "missing" ) Source += " · " + SuperuserLocale.Text( "Not found in this game" );
		Example = Kind == "missing" ? "" : SuperuserLocale.Format( "Your value: {0}", example == "" ? "—" : example, null, null );
		_words = (Key + " " + name + " " + Label + " " + component + " " + Source).ToLowerInvariant();
	}

	static string Field( JsonObject row, string field, int maximum )
	{
		var value = SuperuserJson.Text( row, field, maximum, Title );
		if ( !SBReader.VisibleLabel( value ) ) throw new Exception( "Invalid stat text." );
		return value;
	}

	public bool Matches( string[] terms, string group, bool modified )
	{
		if ( modified && !Modified ) return false;
		for ( int i = 0; terms is not null && i < terms.Length; i++ )
			if ( !group.Contains( terms[i] ) && !_words.Contains( terms[i] ) ) return false;
		return true;
	}
}
