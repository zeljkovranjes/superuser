/// <summary>
/// Creates a rank (owners only): its key (lowercase, as commands type it), its immunity and the rank it inherits
/// (player by default, so it starts with what everyone has). Undo deletes it again.
/// </summary>
public sealed class SuperuserRanksNew : Sandbox.UI.Panel
{
	SuperuserRanksContext _context;
	SuperuserModal _modal;
	SuperuserTextField _id;
	SuperuserSlider _immunity;
	SuperuserDropdown _parent;
	Sandbox.UI.Label _problem;

	string _source;

	public static void Open( Sandbox.UI.Panel anyPanel, SuperuserRanksContext context, string source )
	{
		if ( !SuperuserRanksRules.MayEdit( context.Data ) || context.Ranks.Count >= SuperuserRanksRules.MostRanks ) return;
		if ( source == SuperuserRanksRules.Owner || (source != "" && context.Find( source ) is null) ) return;
		var title = source == "" ? SuperuserLocale.Text( "New Rank" ) : SuperuserLocale.Text( "Duplicate rank" );
		var modal = SuperuserModal.Open( anyPanel, "sm", title, source == "" ? SuperuserLocale.Text( "Set the display name and color after creating the rank." ) : context.Title( source ) );
		var maker = modal.Body.AddChild( new SuperuserRanksNew() );
		maker._source = source;
		maker.Fill( modal, context );
	}

	public SuperuserRanksNew()
	{
		AddClass( "ranks-grant" );
		StyleSheet.Load( "Code/UI/Ranks/SuperuserRanks.scss" );
	}

	void Fill( SuperuserModal modal, SuperuserRanksContext context )
	{
		_modal = modal;
		_context = context;
		SuperuserSectionHeader.Add( this, SuperuserLocale.Text( "Rank ID" ) );
		_id = AddChild( new SuperuserTextField() );
		_id.AddClass( "superuser-field" );
		_id.Placeholder = SuperuserLocale.Text( "Lowercase, e.g. trusted or senior-mod" );
		_id.MaxLength = 32;
		if ( _source == "" ) Defaults( context );
		else AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Copies immunity, color, inheritance, permissions and punishment limits. Members and gameplay overrides stay with the original." ), "ranks-note" ) );
		_problem = AddChild( new Sandbox.UI.Label( "", "ranks-problem hidden" ) );
		System.Action cancel = modal.Close;
		modal.AddAction( SuperuserLocale.Text( "Cancel" ), "ghost", cancel );
		System.Action create = Create;
		modal.AddAction( SuperuserLocale.Text( _source == "" ? "Create rank" : "Duplicate" ), "primary", create );
		_id.Focus();
	}

	void Defaults( SuperuserRanksContext context )
	{
		SuperuserSectionHeader.Add( this, SuperuserLocale.Text( "Immunity" ) );
		_immunity = AddChild( new SuperuserSlider() );
		_immunity.Min = 0f;
		_immunity.Max = 99f;
		_immunity.Step = 1f;
		_immunity.Decimals = 0;
		_immunity.Set( 5f, false );
		SuperuserSectionHeader.Add( this, SuperuserLocale.Text( "Inherits" ) );
		_parent = AddChild( new SuperuserDropdown() );
		_parent.SearchById = true;
		_parent.Add( "", SuperuserLocale.Text( "Nothing" ) );
		var ranks = context.Ranks;
		for ( int i = 0; i < ranks.Count; i++ )
			if ( ranks[i].Id != SuperuserRanksRules.Owner ) _parent.Add( ranks[i].Id, SuperuserRanksRules.Title( ranks[i] ) );
		_parent.Set( SuperuserRanksRules.Player, false );
	}

	void Create()
	{
		if ( !SuperuserRanksRules.MayEdit( _context.Data ) || (_source != "" && _context.Find( _source ) is null) ) { _modal.Close(); return; }
		_problem.RemoveClass( "hidden" );
		var id = (_id.Text ?? "").Trim().ToLowerInvariant();
		if ( !SuperuserKey.IsValid( id ) || id.Contains( "." ) )
		{
			_problem.Text = "Use lowercase letters, digits, - or _, starting with a letter.";
			return;
		}
		if ( id == SuperuserRanksRules.Owner || _context.Find( id ) is not null )
		{
			_problem.Text = "There is already a rank called " + id + ".";
			return;
		}
		var line = _source != "" ? "group duplicate " + id + " " + _source
			: "group create " + id + " " + (int)MathF.Round( _immunity.Value ) + " " + (_parent.Value == "" ? "none" : _parent.Value);
		var request = SuperuserMenuSections.Change( this, line, "Created " + id, "group delete " + id );
		if ( request == 0 ) return;
		var context = _context;
		System.Action select = () => { context.Created = id; };
		context.Data.Result( request ).OnSuccess = select;
		_modal.Close();
	}
}
