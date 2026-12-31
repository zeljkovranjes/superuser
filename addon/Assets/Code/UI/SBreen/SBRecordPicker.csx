/// <summary>Search the module's ordered categories without changing the draft until a choice is made.</summary>
public sealed class SBRecordPicker : Sandbox.UI.Panel
{
	SuperuserTextField _search;
	Sandbox.UI.Panel _list;
	SuperuserStatusMark _empty;
	string _typed = "";
	Dictionary<string, Sandbox.UI.Panel> _groups = new Dictionary<string, Sandbox.UI.Panel>();
	Dictionary<SuperuserButton, string> _index = new Dictionary<SuperuserButton, string>();

	public static void Open( SBRecordInspector editor )
	{
		var modal = SuperuserModal.Open( editor, "m", editor.AddLabel, "" );
		editor.Owner.Dialog( modal );
		modal.StyleSheet.Load( SBRecordCollection.Sheet );
		modal.Body.RemoveClass( "superuser-scroll" );
		var picker = modal.Body.AddChild( new SBRecordPicker() );
		picker.AddClass( "record-picker" );
		picker._search = SuperuserSearchInput.Plain( picker, SuperuserLocale.Text( "Search" ) + " " + editor.Owner.Schema.Parts.ToLowerInvariant(), "", 128 );
		picker._list = picker.AddChild<Sandbox.UI.Panel>( "record-catalog superuser-scroll" );
		picker._list.CanDragScroll = false;
		foreach ( var variant in editor.Owner.Schema.Variants ) picker.AddOption( editor, modal, variant );
		picker._empty = SuperuserEmptyState.Add( picker._list, SuperuserLocale.Text( "No matching entries" ) );
		picker._empty.AddClass( "hidden" );
		picker._search.Focus();
	}

	void AddOption( SBRecordInspector editor, SuperuserModal modal, SBRecordVariant variant )
	{
		if ( !_groups.ContainsKey( variant.Category ) )
		{
			var group = _list.AddChild<Sandbox.UI.Panel>( "record-group" );
			SuperuserSectionHeader.Add( group, variant.Category );
			_groups[variant.Category] = group;
		}
		System.Action choose = () =>
		{
			if ( modal.Layer.IsClosing || !editor.IsValid() ) return;
			modal.Close();
			editor.Append( variant );
		};
		var button = _groups[variant.Category].AddChild( new SuperuserButton( "", "ghost ui-content-row record-open record-option", choose ) );
		SuperuserIcons.Add( button, SBRecordPart.Icon( variant ) ).AddClass( "record-icon" );
		var text = button.AddChild<Sandbox.UI.Panel>( "record-caption" );
		SuperuserText.Clip( text.AddChild( new Sandbox.UI.Label( variant.Title, "record-name" ) ) );
		if ( variant.Description != "" ) text.AddChild( new Sandbox.UI.Label( variant.Description, "record-desc" ) );
		SuperuserStatusBadge.Add( button, variant.Trigger, "muted" );
		if ( !variant.Repeatable && editor.FindPart( variant ) is not null )
		{
			SuperuserStatusBadge.Add( button, SuperuserLocale.Text( "Added" ), "ok" );
			button.SetEnabled( false, SuperuserLocale.Text( "Already added." ) );
		}
		else SuperuserIcons.Add( button, "add" );
		_index.Add( button, (variant.Title + " " + variant.Category + " " + variant.Trigger + " " + variant.Description).ToLowerInvariant() );
	}

	public override void Tick()
	{
		base.Tick();
		if ( _search.Text == _typed ) return;
		_typed = _search.Text ?? "";
		var query = _typed.Trim().ToLowerInvariant();
		var any = false;
		foreach ( var group in _groups.Values ) group.AddClass( "hidden" );
		foreach ( var button in _index.Keys )
		{
			var match = query == "" || _index[button].Contains( query );
			button.SetClass( "hidden", !match );
			if ( !match ) continue;
			button.Parent.RemoveClass( "hidden" );
			any = true;
		}
		_empty.SetClass( "hidden", any );
		_list.ScrollOffset = Vector2.Zero;
	}
}
