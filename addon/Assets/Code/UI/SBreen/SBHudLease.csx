/// <summary>Preserve the exact prior inline opacity, including unset. Never change input routing.</summary>
public sealed class SBHudLease
{
	public Sandbox.UI.Panel Target;
	public string Area;
	public bool Native;
	float? _opacity;
	bool _masked;

	public void Apply()
	{
		if ( !Target.IsValid() || Target.IsDeleting ) return;
		if ( !Native && (Mouse.Visible || Target.HasFocus || Target.HasMouseCapture || Target.HasActive) ) { Release(); return; }
		if ( !_masked || Target.Style.Opacity != 0f ) _opacity = Target.Style.Opacity;
		if ( !_masked || Target.Style.Opacity != 0f ) Target.Style.Opacity = 0f;
		_masked = true;
	}

	public void Release()
	{
		if ( _masked && Target.IsValid() && Target.Style.Opacity == 0f ) Target.Style.Opacity = _opacity;
		_masked = false;
	}
}
