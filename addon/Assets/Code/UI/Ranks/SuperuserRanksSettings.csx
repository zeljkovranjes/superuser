/// <summary>Core properties above the permission cards. Edits are independent host changes, each with its own Undo.</summary>
public sealed class SuperuserRanksSettings : Sandbox.UI.Panel
{
	const float SettleSeconds = 0.5f;

	SuperuserRanksContext _context;
	// Owners are not a group: only their name and color can change.
	bool _owner;
	SuperuserMenuRank _rank;
	SuperuserMenuRank _definition;
	SuperuserTextField _name;
	SuperuserColourSwatch _swatch;
	SuperuserButton _colour;
	SuperuserIconButton _clearColour;
	SuperuserPopover _picker;
	SuperuserSlider _immunity;
	Sandbox.UI.Panel _parents;
	SuperuserDropdown _addParent;
	SuperuserDropdown _ban;
	SuperuserDropdown _gag;
	List<SuperuserMenuRank> _shown = new List<SuperuserMenuRank>();
	string _nameStart;
	int _nameRequest;
	int _immunityRequest;
	float _movedAt = -1f;

	public SuperuserRanksSettings( SuperuserRanksContext context, bool owner = false )
	{
		_context = context;
		_owner = owner;
		AddClass( "ranks-settings ui-row-group" );
		var identity = AddChild<Sandbox.UI.Panel>( "rank-property-pair" );
		var name = identity.AddChild( new SuperuserPropertyRow( SuperuserLocale.Text( "Name" ), "rank-name" ) );
		_name = name.AddChild( new SuperuserTextField() );
		_name.AddClass( "superuser-field" );
		_name.MaxLength = SuperuserGroup.MaximumDisplayNameLength;
		System.Action begin = () => { _nameStart = _name.Text; };
		System.Action finish = () => { SubmitName(); };
		_name.AddEventListener( "onfocus", begin );
		_name.AddEventListener( "onblur", finish );
		System.Func<string, bool> keys = key =>
		{
			if ( key != "enter" && key != "pad_enter" && key != "escape" ) return false;
			if ( key == "escape" )
			{
				SuperuserEscape.Take();
				_nameStart = null;
				_name.Text = SuperuserRanksRules.Title( _rank );
			}
			_name.Blur();
			return true;
		};
		_name.Keys = keys;

		var colour = identity.AddChild( new SuperuserPropertyRow( SuperuserLocale.Text( "Color" ), "rank-color" ) );
		var controls = colour.AddChild<Sandbox.UI.Panel>( "rank-colour" );
		_swatch = controls.AddChild( new SuperuserColourSwatch() );
		System.Action choose = () => { PickColour(); };
		_swatch.Clicked = choose;
		_colour = controls.AddChild( new SuperuserButton( "", "ghost", choose ) );
		System.Action clear = () => { SetColour( "" ); };
		_clearColour = controls.AddChild( new SuperuserIconButton( "reset", SuperuserLocale.Text( "Clear color" ), "", clear ) );
		colour.ResetWith = clear;

		var hierarchy = AddChild<Sandbox.UI.Panel>( "rank-property-pair" );
		var immunity = hierarchy.AddChild( new SuperuserPropertyRow( SuperuserLocale.Text( "Immunity" ), "rank-immunity" ) );
		_immunity = immunity.AddSlider();
		_immunity.Min = 0f;
		_immunity.Max = SuperuserGroup.MaximumImmunity;
		_immunity.Step = 1f;
		_immunity.Decimals = 0;
		System.Action<float> moved = value => { _movedAt = RealTime.Now; };
		_immunity.Changed = moved;
		var inherits = hierarchy.AddChild( new SuperuserPropertyRow( SuperuserLocale.Text( "Inherits" ), "rank-parents" ) );
		var choices = inherits.AddChild<Sandbox.UI.Panel>( "rank-inheritance" );
		_parents = choices.AddChild<Sandbox.UI.Panel>( "ranks-parents" );
		_addParent = choices.AddChild( new SuperuserDropdown() );
		_addParent.SearchById = true;
		System.Action<string> added = parent => { Inherit( parent ); };
		_addParent.Changed = added;

		var limits = AddChild<Sandbox.UI.Panel>( "rank-property-pair" );
		foreach ( var pair in new Sandbox.UI.Panel[] { identity, hierarchy, limits } ) SUNetGate.Over( pair, context.Data, "group" );
		_ban = Limit( limits, SuperuserLocale.Text( "Longest ban" ), "ban" );
		_gag = Limit( limits, SuperuserLocale.Text( "Longest gag" ), "gag" );
		hierarchy.SetClass( "hidden", owner );
		limits.SetClass( "hidden", owner );
	}

	SuperuserDropdown Limit( Sandbox.UI.Panel pair, string title, string kind )
	{
		var row = pair.AddChild( new SuperuserPropertyRow( title, "rank-limit" ) );
		var dropdown = row.AddDropdown();
		SuperuserRanksUi.AddLimits( dropdown );
		System.Action<string> changed = value => { SetLimit( dropdown, kind, value ); };
		dropdown.Changed = changed;
		return dropdown;
	}

	bool MayEdit()
	{
		if ( !_name.IsValid() || _rank is null || !SuperuserRanksRules.MayEdit( _context.Data ) ) return false;
		var current = _context.Find( _rank.Id );
		if ( _owner ) return current is not null && current.Id == SuperuserRanksRules.Owner;
		return current is not null && current.Id != SuperuserRanksRules.Owner && current.EffectiveImmunity < _context.Data.Immunity();
	}

	/// <summary>Only replace a field when its own host value moves. A new selection cancels any pending local draft.</summary>
	public void TakeIn( SuperuserMenuRank rank, bool fresh )
	{
		var previous = _rank;
		fresh = fresh || previous is null || previous.Id != rank.Id;
		_rank = rank;
		if ( fresh )
		{
			Dismiss();
			_definition = null;
			_nameRequest = 0;
			_immunityRequest = 0;
			ShowLimit( _ban, null );
			ShowLimit( _gag, null );
		}
		if ( fresh || previous.Title != rank.Title && !_name.HasFocus ) _name.Text = SuperuserRanksRules.Title( rank );
		if ( fresh || previous.ColorHex != rank.ColorHex )
		{
			_swatch.Show( rank.ColorHex );
			_colour.Text = rank.ColorHex == "" ? SuperuserLocale.Text( "Choose" ) : rank.ColorHex;
			_clearColour.SetClass( "hidden", rank.ColorHex == "" );
		}
		if ( fresh || previous.Immunity != rank.Immunity )
		{
			_immunity.Default = rank.Immunity;
			if ( fresh || _movedAt < 0f && !_immunity.IsDragging ) _immunity.Set( rank.Immunity, false );
		}
		if ( fresh || ParentsChanged( previous ) ) ShowParents();
	}

	public void TakeDefinition( SuperuserMenuRank definition )
	{
		if ( definition is null || _rank is null || definition.Id != _rank.Id ) return;
		if ( _definition is null || _definition.BanLimit != definition.BanLimit ) ShowLimit( _ban, definition.BanLimit );
		if ( _definition is null || _definition.GagLimit != definition.GagLimit ) ShowLimit( _gag, definition.GagLimit );
		_definition = definition;
	}

	void SubmitName()
	{
		var start = _nameStart;
		_nameStart = null;
		if ( start is null || !MayEdit() ) return;
		var value = SuperuserMenuLines.Clean( _name.Text ).Trim();
		if ( value == start || value == _rank.DisplayName || !SuperuserGroup.ValidDisplayName( value ) )
		{
			_name.Text = SuperuserRanksRules.Title( _rank );
			return;
		}
		_name.Text = value == "" ? SuperuserRanksRules.Title( _rank ) : value;
		var prefix = "group name " + _rank.Id + " ";
		_nameRequest = SuperuserMenuSections.Change( this, prefix + SuperuserMenuLines.Quote( value ), SuperuserLocale.Text( "Rank name updated" ),
			prefix + SuperuserMenuLines.Quote( _rank.DisplayName ) );
		if ( _nameRequest == 0 ) _name.Text = SuperuserRanksRules.Title( _rank );
	}

	void PickColour()
	{
		if ( !MayEdit() ) return;
		var id = _rank.Id;
		// An empty colour is meaningful. Opening and closing the picker without a choice must not install its initial white.
		var picked = false;
		System.Action<string> changed = value => { picked = true; };
		System.Action<string> committed = value =>
		{
			if ( picked && _picker is not null && _rank.Id == id ) SetColour( value.ToLowerInvariant() );
			_picker = null;
		};
		var panel = SuperuserColourPanel.OpenBelow( _swatch, _rank.ColorHex, changed, committed );
		_picker = panel.Parent as SuperuserPopover;
	}

	void SetColour( string hex )
	{
		if ( !MayEdit() || hex == _rank.ColorHex || !SuperuserGroup.ValidColorHex( hex ) ) return;
		var prefix = "group color " + _rank.Id + " ";
		SuperuserMenuSections.Change( this, prefix + (hex == "" ? "none" : SuperuserMenuLines.Quote( hex )), SuperuserLocale.Text( "Rank color updated" ),
			prefix + (_rank.ColorHex == "" ? "none" : SuperuserMenuLines.Quote( _rank.ColorHex )) );
	}

	// A rank can be renamed or acquire an ancestor without changing the number of ranks. Keep an open picker on unrelated updates.
	bool ParentsChanged( SuperuserMenuRank previous )
	{
		var ranks = _context.Ranks;
		if ( _shown.Count != ranks.Count || previous.Parents.Count != _rank.Parents.Count ) return true;
		for ( int i = 0; i < _rank.Parents.Count; i++ )
			if ( previous.Parents[i] != _rank.Parents[i] ) return true;
		for ( int i = 0; i < ranks.Count; i++ )
		{
			var old = _shown[i];
			var current = ranks[i];
			if ( old.Id != current.Id || old.Title != current.Title || old.SettingRanks.Contains( _rank.Id ) != current.SettingRanks.Contains( _rank.Id ) ) return true;
		}
		return false;
	}

	bool Candidate( SuperuserMenuRank other )
	{
		return other is not null && other.Id != SuperuserRanksRules.Owner && other.Id != _rank.Id && !_rank.Parents.Contains( other.Id )
			&& !other.SettingRanks.Contains( _rank.Id ) && (other.SettingRanks.Count > 0 || !SuperuserRanksRules.Inherits( _context.Ranks, other.Id, _rank.Id ));
	}

	void ShowParents()
	{
		_shown.Clear();
		_shown.AddRange( _context.Ranks );
		_parents.DeleteChildren( true );
		_parents.SetClass( "hidden", _rank.Parents.Count == 0 );
		for ( int i = 0; i < _rank.Parents.Count && i < SuperuserGroup.MaximumParents; i++ )
		{
			var parent = _rank.Parents[i];
			var chip = _parents.AddChild<Sandbox.UI.Panel>( "ranks-parent" );
			var title = _context.Title( parent );
			SuperuserText.Clip( chip.AddChild( new Sandbox.UI.Label( title ) ) );
			System.Action drop = () => { Uninherit( parent ); };
			chip.AddChild( new SuperuserIconButton( "close", SuperuserLocale.Format( "Stop inheriting {0}", title, null, null ), "", drop ) ).AddClass( "inline-remove" );
		}
		_addParent.ClearChoices();
		_addParent.Placeholder = SuperuserLocale.Text( _rank.Parents.Count == 0 ? "Inherit a rank" : "Add" );
		var available = false;
		for ( int i = 0; i < _shown.Count && _rank.Parents.Count < SuperuserGroup.MaximumParents; i++ )
		{
			var other = _shown[i];
			if ( !Candidate( other ) ) continue;
			available = true;
			_addParent.AddWithHint( other.Id, SuperuserRanksRules.Title( other ), other.Id );
		}
		_addParent.SetClass( "disabled", !available );
		_addParent.SetClass( "hidden", !available && _rank.Parents.Count > 0 );
		_addParent.Set( available || _rank.Parents.Count > 0 ? "" : SuperuserLocale.Text( "None" ), false );
	}

	void Inherit( string parent )
	{
		_addParent.Set( "", false );
		if ( parent == "" || !MayEdit() || _rank.Parents.Count >= SuperuserGroup.MaximumParents || !Candidate( _context.Find( parent ) ) ) return;
		var next = new List<string>( _rank.Parents );
		next.Add( parent );
		Parents( next, SuperuserLocale.Format( "{0} now inherits {1}", _rank.Title, _context.Title( parent ), null ) );
	}

	void Uninherit( string parent )
	{
		if ( !MayEdit() || !_rank.Parents.Contains( parent ) ) return;
		var next = new List<string>( _rank.Parents );
		next.Remove( parent );
		Parents( next, SuperuserLocale.Format( "{0} no longer inherits {1}", _rank.Title, _context.Title( parent ), null ) );
	}

	void Parents( List<string> next, string done )
	{
		var prefix = "group parents " + _rank.Id + " ";
		SuperuserMenuSections.Change( this, prefix + SuperuserRanksRules.ParentsArgument( next ), done, prefix + SuperuserRanksRules.ParentsArgument( _rank.Parents ) );
	}

	static void ShowLimit( SuperuserDropdown dropdown, string limit )
	{
		dropdown.SetClass( "disabled", limit is null );
		var duration = SuperuserDuration.Parse( limit );
		dropdown.Default = duration is null || duration.IsPermanent ? "" : duration.Text();
		dropdown.Loading( limit is null );
		dropdown.Set( dropdown.Default, false );
	}

	void SetLimit( SuperuserDropdown dropdown, string kind, string value )
	{
		if ( _definition is null || !MayEdit() ) return;
		var old = dropdown.Default;
		if ( value == old ) return;
		// Keep showing the host's value until confirmed, including on a refusal.
		dropdown.Set( old, false );
		var prefix = "group limit " + _rank.Id + " " + kind + " ";
		var done = SuperuserLocale.Text( kind == "ban" ? "Ban limit updated" : "Gag limit updated" );
		SuperuserMenuSections.Change( this, prefix + (value == "" ? "none" : value), done, prefix + (old == "" ? "none" : old) );
	}

	public void Pulse()
	{
		if ( _rank is null ) return;
		if ( _nameRequest != 0 )
		{
			var result = _context.Data.Result( _nameRequest );
			if ( result is null || result.State != "pending" )
			{
				if ( (result is null || result.State != "ok") && !_name.HasFocus ) _name.Text = SuperuserRanksRules.Title( _rank );
				_nameRequest = 0;
			}
		}
		if ( _immunityRequest != 0 )
		{
			var result = _context.Data.Result( _immunityRequest );
			if ( result is not null && result.State == "pending" ) return;
			if ( (result is null || result.State != "ok") && _movedAt < 0f ) _immunity.Set( _rank.Immunity, false );
			_immunityRequest = 0;
		}
		if ( _movedAt < 0f || _immunity.IsDragging || _immunity.HasClass( "typing" ) || RealTime.Now - _movedAt < SettleSeconds ) return;
		_movedAt = -1f;
		if ( !MayEdit() ) return;
		var value = (int)MathF.Round( _immunity.Value );
		if ( value == _rank.Immunity ) return;
		var prefix = "group immunity " + _rank.Id + " ";
		_immunityRequest = SuperuserMenuSections.Change( this, prefix + value,
			SuperuserLocale.Format( "{0} now has immunity {1}", _rank.Title, value.ToString(), null ), prefix + _rank.Immunity );
		if ( _immunityRequest == 0 ) _immunity.Set( _rank.Immunity, false );
	}

	void Dismiss()
	{
		_nameStart = null;
		if ( _name.HasFocus ) _name.Blur();
		_movedAt = -1f;
		_addParent.Close();
		_ban.Close();
		_gag.Close();
		var picker = _picker;
		_picker = null;
		if ( picker is not null && picker.IsValid() ) picker.Close();
	}

	// Dropdowns and the colour popover live on the menu layer, outside the tab the shell hides on access loss.
	public override void Tick()
	{
		base.Tick();
		if ( _rank is null || SuperuserRanksRules.MayEdit( _context.Data ) ) return;
		Dismiss();
		_rank = null;
		_definition = null;
	}
}
