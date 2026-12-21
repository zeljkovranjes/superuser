/// <summary>
/// Pure HUD/UI color and palette helpers inspired by GMod Color and Superuser UI tokens.
/// Canonical single-color interchange format: uppercase #RRGGBB when opaque (alpha = 255) or #RRGGBBAA when translucent;
/// parsers accept #rgb, #rrggbb and #rrggbbaa in any case. Multi-color palettes use text.pack rows of 1-32 canonical colors.
/// </summary>
public static class SBPaletteCatalog
{
	public static void Load()
	{
		SBCatalog.Pure( 10, "color.valid", "text:string", "bool", "True for #rgb, #rrggbb or #rrggbbaa hex text in any case, with no extra whitespace." );
		SBCatalog.Pure( 10, "color.normalize", "color:string", "string", "Format #rgb, #rrggbb or #rrggbbaa as canonical uppercase #RRGGBB when opaque or #RRGGBBAA when translucent." );
		SBCatalog.Pure( 10, "color.rgb", "r:int g:int b:int alpha?:number", "string", "Build canonical hex from 0-255 RGB channels and optional 0-1 alpha (default 1)." );
		SBCatalog.Pure( 10, "color.hsv", "hue:number saturation:number value:number alpha?:number", "string", "Build canonical hex from hue degrees (wraps), 0-1 saturation, 0-1 value and optional 0-1 alpha." );
		SBCatalog.Pure( 10, "color.hsl", "hue:number saturation:number lightness:number alpha?:number", "string", "Build canonical hex from hue degrees (wraps), 0-1 saturation, 0-1 lightness and optional 0-1 alpha." );
		SBCatalog.Pure( 10, "color.hwb", "hue:number whiteness:number blackness:number alpha?:number", "string", "Build canonical hex from hue degrees (wraps), 0-1 whiteness, 0-1 blackness and optional 0-1 alpha." );
		SBCatalog.Pure( 10, "color.named", "name:string fallback?:string", "string", "Resolve a Superuser theme token or named color to canonical hex, or normalized fallback (empty if omitted or blank)." );
		SBCatalog.Pure( 10, "color.kelvin", "temperature:number alpha?:number", "string", "Approximate correlated color temperature from 1000 to 15000 Kelvin with optional 0-1 alpha." );

		SBCatalog.Pure( 10, "color.red", "color:string", "int", "Red channel byte from 0 to 255." );
		SBCatalog.Pure( 10, "color.green", "color:string", "int", "Green channel byte from 0 to 255." );
		SBCatalog.Pure( 10, "color.blue", "color:string", "int", "Blue channel byte from 0 to 255." );
		SBCatalog.Pure( 10, "color.alpha", "color:string", "number", "Alpha opacity fraction from 0 to 1." );
		SBCatalog.Pure( 10, "color.hue", "color:string", "number", "HSV/HSL hue in degrees [0, 360), returning 0 for grayscale." );
		SBCatalog.Pure( 10, "color.saturation", "color:string", "number", "HSV saturation from 0 to 1." );
		SBCatalog.Pure( 10, "color.value", "color:string", "number", "HSV brightness value from 0 to 1." );
		SBCatalog.Pure( 10, "color.lightness", "color:string", "number", "HSL lightness from 0 to 1." );
		SBCatalog.Pure( 10, "color.hsl_saturation", "color:string", "number", "HSL saturation from 0 to 1." );

		SBCatalog.Pure( 10, "color.with_alpha", "color:string alpha:number", "string", "Replace alpha with a fraction from 0 to 1, returning #RRGGBB when 1 or #RRGGBBAA otherwise." );
		SBCatalog.Pure( 10, "color.scale_alpha", "color:string factor:number", "string", "Multiply existing alpha by a nonnegative factor, clamped to 0..1." );
		SBCatalog.Pure( 10, "color.set_hue", "color:string degrees:number", "string", "Set HSV hue in degrees (wraps), preserving saturation, value and alpha." );
		SBCatalog.Pure( 10, "color.shift_hue", "color:string degrees:number", "string", "Rotate HSV hue by signed degrees, preserving saturation, value and alpha." );
		SBCatalog.Pure( 10, "color.saturate", "color:string delta:number", "string", "Shift HSL saturation by signed delta in [-1, 1], clamped to 0..1 while preserving hue, lightness and alpha." );
		SBCatalog.Pure( 10, "color.lighten", "color:string delta:number", "string", "Shift HSL lightness by signed delta in [-1, 1] (negative darkens), clamped to 0..1 while preserving hue, saturation and alpha." );
		SBCatalog.Pure( 10, "color.shade", "color:string amount:number", "string", "Mix toward black (-1..0) or white (0..1) while preserving alpha." );
		SBCatalog.Pure( 10, "color.invert", "color:string", "string", "Invert RGB channels (255 minus channel) while preserving alpha." );
		SBCatalog.Pure( 10, "color.grayscale", "color:string", "string", "Convert RGB to Rec.709 perceptual grayscale while preserving alpha." );
		SBCatalog.Pure( 10, "color.gamma", "color:string exponent:number", "string", "Apply positive gamma exponent (0.1 to 10) to RGB channels while preserving alpha." );

		SBCatalog.Pure( 10, "color.mix", "from:string to:string t:number", "string", "Linear RGBA interpolation with t clamped to 0..1." );
		SBCatalog.Pure( 10, "color.mix_hsv", "from:string to:string t:number", "string", "Shortest-arc HSV interpolation with linear alpha and t clamped to 0..1." );
		SBCatalog.Pure( 10, "color.mix_hsl", "from:string to:string t:number", "string", "Shortest-arc HSL interpolation with linear alpha and t clamped to 0..1." );
		SBCatalog.Pure( 10, "color.over", "foreground:string background:string", "string", "Porter-Duff alpha-over composite of foreground onto background." );
		SBCatalog.Pure( 10, "color.multiply", "a:string b:string", "string", "Componentwise RGB multiply blend, preserving a's alpha." );
		SBCatalog.Pure( 10, "color.screen", "a:string b:string", "string", "Componentwise RGB screen blend (1 - (1 - a)(1 - b)), preserving a's alpha." );
		SBCatalog.Pure( 10, "color.distance", "a:string b:string", "number", "Normalized perceptual redmean RGB distance from 0 (identical) to 1 (black vs white), ignoring alpha." );

		SBCatalog.Pure( 10, "color.luminance", "color:string", "number", "WCAG 2.1 sRGB relative luminance from 0 (black) to 1 (white)." );
		SBCatalog.Pure( 10, "color.contrast", "foreground:string background:string", "number", "WCAG 2.1 contrast ratio from 1 to 21, compositing translucent foreground over background first." );
		SBCatalog.Pure( 10, "color.is_dark", "color:string", "bool", "True when WCAG relative luminance is at or below 0.179 (white text contrasts better than black)." );
		SBCatalog.Pure( 10, "color.readable", "foreground:string background:string minimum?:number", "bool", "True when WCAG contrast meets minimum (1 to 21, default 4.5 for AA body text)." );
		SBCatalog.Pure( 10, "color.on", "background:string light?:string dark?:string", "string", "Choose light (default #FFFFFF) or dark (default #121316) by higher WCAG contrast against background." );
		SBCatalog.Pure( 10, "color.ensure_contrast", "foreground:string background:string minimum?:number", "string", "Adjust foreground lightness toward higher contrast against background to meet minimum (1 to 21, default 4.5), preserving alpha." );

		SBCatalog.Pure( 10, "palette.valid", "row:string", "bool", "True for a text.pack row of 1 to 32 valid #rgb, #rrggbb or #rrggbbaa hex colors." );
		SBCatalog.Pure( 10, "palette.theme", "name:string", "string", "Built-in text.pack swatch row for superuser, status, classic, ranks or hud." );
		SBCatalog.Pure( 10, "palette.ramp", "from:string to:string count:int space?:string", "string", "Build a text.pack gradient of 2 to 32 colors from start to end in rgb (default), hsv or hsl." );
		SBCatalog.Pure( 10, "palette.stops", "row:string t:number space?:string", "string", "Sample a 1-32 stop text.pack palette at t clamped to 0..1 in rgb (default), hsv or hsl." );
		SBCatalog.Pure( 10, "palette.harmony", "base:string scheme:string", "string", "Generate a text.pack color harmony: complementary, analogous, triadic, split, tetradic or monochrome." );
		SBCatalog.Pure( 10, "palette.shades", "base:string count:int", "string", "Generate 2 to 32 dark-to-light shades and tints of base's hue as a text.pack row." );
		SBCatalog.Pure( 10, "palette.distinct", "count:int saturation?:number lightness?:number start_hue?:number", "string", "Generate 1 to 32 golden-angle separated team or category colors as a text.pack row." );
		SBCatalog.Pure( 10, "palette.best_contrast", "row:string background:string", "string", "Pick the color from a 1-32 item text.pack palette with the highest WCAG contrast against background." );
		SBCatalog.Pure( 10, "palette.nearest", "row:string target:string", "string", "Pick the color from a 1-32 item text.pack palette closest to target by perceptual RGB distance." );
		SBCatalog.Pure( 10, "palette.surface_pair", "accent:string dark?:bool", "string", "Derive an accessible 6-color text.pack UI theme (background, surface, border, accent, text, muted) for dark (default) or light mode." );
	}
}
