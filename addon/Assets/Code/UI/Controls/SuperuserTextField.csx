/// <summary>Use the text layout's caret, including graphemes, wrapping and IME. Only the focused field needs a stem.</summary>
public class SuperuserEntry : Sandbox.UI.TextEntry
{
	// Breen resolves inherited field writes on the concrete input type.
	public Sandbox.UI.Label CaretLabel;
	public Sandbox.UI.Panel CaretStem;
	public int StemIndex = -1;
	public float StemMovedAt;
	public Rect StemBounds;

	/// <summary>Optional editor-wide history. Ordinary fields keep their native editing shortcuts.</summary>
	public System.Action<bool> HistoryStep { get; set; }

	public override void OnButtonTyped( Sandbox.UI.ButtonEvent e )
	{
		var step = HistoryStep;
		if ( step is not null && e.HasCtrl && !e.HasAlt && !ReadOnly && !Disabled )
		{
			var key = e.Button.ToLowerInvariant();
			if ( key == "z" || !e.HasShift && (key == "r" || key == "y") )
			{
				e.StopPropagation = true;
				step( key != "z" || e.HasShift );
				return;
			}
		}
		base.OnButtonTyped( e );
	}

	public override void Tick()
	{
		base.Tick();
		if ( !HasFocus || HasClass( "code-entry" ) )
		{
			if ( StemIndex >= 0 && CaretStem is not null ) { StemIndex = -1; CaretStem.AddClass( "hidden" ); }
			return;
		}
		if ( CaretStem is null )
		{
			foreach ( var child in Children )
				if ( child is Sandbox.UI.Label label && label.HasClass( "content-label" ) ) { CaretLabel = label; break; }
			if ( CaretLabel is null ) return;
			CaretStem = AddChild<Sandbox.UI.Panel>( "superuser-caret" );
			CaretStem.Style.PointerEvents = Sandbox.UI.PointerEvents.None;
		}
		if ( StemIndex != CaretPosition )
		{
			StemIndex = CaretPosition;
			StemMovedAt = RealTime.Now;
		}
		var elapsed = RealTime.Now - StemMovedAt;
		var hide = CaretLabel.HasSelection() || elapsed >= 0.5f && (elapsed - 0.5f) % 1f >= 0.5f;
		CaretStem.SetClass( "hidden", hide );
		if ( hide ) return;

		var caret = CaretLabel.GetCaretRect( CaretPosition );
		var height = MathF.Max( 14f, caret.Height * 1.25f );
		caret.Top = MathF.Floor( caret.Top - (height - caret.Height) * 0.5f );
		caret.Height = height;
		caret.Left = MathF.Floor( caret.Left );
		caret.Width = 2f;
		caret = Rect.Intersect( caret, Box.Rect );
		caret.Position -= Box.Rect.Position - ScrollOffset;
		if ( caret == StemBounds ) return;
		StemBounds = caret;
		CaretStem.Style.Left = Sandbox.UI.Length.Pixels( caret.Left * ScaleFromScreen );
		CaretStem.Style.Top = Sandbox.UI.Length.Pixels( caret.Top * ScaleFromScreen );
		CaretStem.Style.Height = Sandbox.UI.Length.Pixels( caret.Height * ScaleFromScreen );
		CaretStem.Style.Width = Sandbox.UI.Length.Pixels( caret.Width * ScaleFromScreen );
	}
}

/// <summary>
/// A text field that offers its keys to its owner first (<see cref="Keys"/>): a search field steering the list under
/// it with ↑ ↓ Enter, which a plain TextEntry keeps for its caret.
/// </summary>
public sealed class SuperuserTextField : SuperuserEntry
{
	/// <summary>Offered each key's name (lower case) first; returns true when it used it.</summary>
	public System.Func<string, bool> Keys { get; set; }

	/// <summary>Offer Shift+Enter separately and consume the typed newline after a handled Enter.</summary>
	public bool RouteLineBreaks { get; set; }
	bool _swallowBreak;

	public override void OnKeyTyped( char key )
	{
		if ( _swallowBreak && (key == '\n' || key == '\r') ) { _swallowBreak = false; return; }
		base.OnKeyTyped( key );
	}

	public override void OnButtonTyped( Sandbox.UI.ButtonEvent e )
	{
		_swallowBreak = false;
		var keys = Keys;
		if ( keys is null ) { base.OnButtonTyped( e ); return; }
		var key = e.Button.ToLowerInvariant();
		var enter = RouteLineBreaks && (key == "enter" || key == "pad_enter");
		if ( keys.Invoke( enter && e.HasShift ? "shift+enter" : key ) )
		{
			_swallowBreak = enter;
			e.StopPropagation = true;
			return;
		}
		base.OnButtonTyped( e );
	}
}
