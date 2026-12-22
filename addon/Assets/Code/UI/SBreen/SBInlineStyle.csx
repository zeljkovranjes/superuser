/// <summary>Takes one inline property off a panel again, so its sheet applies. In this engine "unset" is a value of its
/// own: it stays on the panel, wins over the sheet and leaves a circle square.</summary>
public static class SBInlineStyle
{
	public static void Set( PanelStyle style, string key, string value )
	{
		if ( value is not null ) style.Set( key, value );
		else Remove( style, key );
	}

	static void Remove( PanelStyle style, string key )
	{
		switch ( key )
		{
			case "position": style.Position = null; return;
			case "left": style.Left = null; return;
			case "right": style.Right = null; return;
			case "top": style.Top = null; return;
			case "bottom": style.Bottom = null; return;
			case "width": style.Width = null; return;
			case "min-width": style.MinWidth = null; return;
			case "max-width": style.MaxWidth = null; return;
			case "height": style.Height = null; return;
			case "min-height": style.MinHeight = null; return;
			case "max-height": style.MaxHeight = null; return;
			case "flex-basis": style.FlexBasis = null; return;
			case "flex-grow": style.FlexGrow = null; return;
			case "flex-shrink": style.FlexShrink = null; return;
			case "flex-direction": style.FlexDirection = null; return;
			case "flex-wrap": style.FlexWrap = null; return;
			case "align-items": style.AlignItems = null; return;
			case "align-self": style.AlignSelf = null; return;
			case "justify-content": style.JustifyContent = null; return;
			case "display": style.Display = null; return;
			case "opacity": style.Opacity = null; return;
			case "color": style.FontColor = null; return;
			case "background-color": style.BackgroundColor = null; return;
			case "font-family": style.FontFamily = null; return;
			case "font-size": style.FontSize = null; return;
			case "font-weight": style.FontWeight = null; return;
			case "line-height": style.LineHeight = null; return;
			case "letter-spacing": style.LetterSpacing = null; return;
			case "text-align": style.TextAlign = null; return;
			case "text-overflow": style.TextOverflow = null; return;
			case "white-space": style.WhiteSpace = null; return;
			case "row-gap": style.RowGap = null; return;
			case "column-gap": style.ColumnGap = null; return;
			case "gap":
				style.RowGap = null;
				style.ColumnGap = null;
				return;
			case "overflow":
				style.OverflowX = null;
				style.OverflowY = null;
				return;
			case "margin":
				style.MarginLeft = null;
				style.MarginTop = null;
				style.MarginRight = null;
				style.MarginBottom = null;
				return;
			case "padding":
				style.PaddingLeft = null;
				style.PaddingTop = null;
				style.PaddingRight = null;
				style.PaddingBottom = null;
				return;
			case "border-radius":
				style.BorderTopLeftRadius = null;
				style.BorderTopRightRadius = null;
				style.BorderBottomLeftRadius = null;
				style.BorderBottomRightRadius = null;
				style.BorderTopLeftRadiusV = null;
				style.BorderTopRightRadiusV = null;
				style.BorderBottomLeftRadiusV = null;
				style.BorderBottomRightRadiusV = null;
				return;
		}
		// No sheet sets the rest on a widget.
		style.Set( key, "unset" );
	}
}
