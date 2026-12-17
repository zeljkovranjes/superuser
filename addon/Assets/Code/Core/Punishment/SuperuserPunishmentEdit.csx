/// <summary>
/// Owners' edits of the punishment rules: a rank's longest ban or gag, when warning points expire, and the
/// warning-points escalation steps. Each returns new rules (the given ones are left as they were, so the change can be
/// journaled before it is applied) or throws why not in plain words.
/// </summary>
public static class SuperuserPunishmentEdit
{
	/// <summary>A template's forget window, reason and one or more ladder steps, separated by pipes.</summary>
	public static SuperuserPunishmentTemplate ParseTemplate( string id, string detail )
	{
		var parts = (detail ?? "").Split( '|' );
		if ( parts.Length < 3 ) throw new Exception( "Add a template as days|reason|step, e.g. 30|Chat spam|warn 1|gag 1h." );
		var window = parts[0].Trim();
		var days = SuperuserArgumentParser.IsInteger( window ) ? SuperuserArgumentParser.ReadInteger( window ) : -1;
		if ( days < 0 || days > SuperuserPunishmentTemplate.MaximumForgetDays )
			throw new Exception( $"Forget offences after 0-{SuperuserPunishmentTemplate.MaximumForgetDays} days (0 keeps them forever)." );
		var template = new SuperuserPunishmentTemplate( id, parts[1].Trim(), (int)days );
		for ( var i = 2; i < parts.Length; i++ )
		{
			var step = parts[i].Trim().ToLowerInvariant();
			var space = step.IndexOf( ' ' );
			var kind = space < 0 ? step : step.Substring( 0, space );
			var value = space < 0 ? "" : step.Substring( space + 1 ).Trim();
			if ( kind == "warn" )
			{
				var points = SuperuserArgumentParser.IsInteger( value ) ? SuperuserArgumentParser.ReadInteger( value ) : -1;
				if ( points < 1 || points > SuperuserModerationRecord.MaximumPoints )
					throw new Exception( $"Use warn followed by 1-{SuperuserModerationRecord.MaximumPoints} points." );
				template.Then( SuperuserPunishmentStep.Warn( (int)points ) );
			}
			else
			{
				if ( kind == "kick" && value != "" ) throw new Exception( "A kick takes no length." );
				template.Then( ParseStep( kind, value ) );
			}
		}
		return template;
	}

	/// <summary>The rules with the given template added or removed.</summary>
	public static SuperuserPunishmentSettings WithTemplate( SuperuserPunishmentSettings settings, SuperuserPunishmentTemplate template, bool add )
	{
		var copy = Copy( settings );
		if ( add ) copy.AddTemplate( template );
		else if ( !copy.RemoveTemplate( template is null ? "" : template.Id ) ) throw new Exception( "That template isn't there." );
		return copy;
	}

	/// <summary>The rules with <c>group</c>'s longest <c>kind</c> set to <c>longest</c>, or cleared (no limit) when null.</summary>
	public static SuperuserPunishmentSettings WithLimit( SuperuserPunishmentSettings settings, string group, SuperuserModerationKind kind, SuperuserDuration longest )
	{
		var copy = Copy( settings );
		if ( longest is null ) copy.Limits.Clear( group, kind );
		else copy.Limits.Set( group, kind, longest );
		return copy;
	}

	/// <summary>The rules with warning points expiring after <c>days</c>.</summary>
	public static SuperuserPunishmentSettings WithExpiry( SuperuserPunishmentSettings settings, int days )
	{
		var warnings = new SuperuserWarningPolicy( days );
		foreach ( var step in settings.Warnings.Steps() ) warnings.At( step );
		return Rebuilt( settings, warnings );
	}

	/// <summary>The rules with the escalation at <c>points</c> set to <c>step</c> (replacing one there), or removed when null.</summary>
	public static SuperuserPunishmentSettings WithEscalation( SuperuserPunishmentSettings settings, int points, SuperuserPunishmentStep step )
	{
		var warnings = new SuperuserWarningPolicy( settings.Warnings.ExpireAfterDays );
		foreach ( var existing in settings.Warnings.Steps() )
			if ( existing.Threshold != points ) warnings.At( existing );
		if ( step is not null ) warnings.At( new SuperuserEscalationStep( points, step ) );
		return Rebuilt( settings, warnings );
	}

	/// <summary>The escalation step at exactly <c>points</c>, or null.</summary>
	public static SuperuserPunishmentStep EscalationAt( SuperuserPunishmentSettings settings, int points )
	{
		foreach ( var step in settings.Warnings.Steps() )
			if ( step.Threshold == points ) return step.Punishment;
		return null;
	}

	/// <summary>
	/// An escalation punishment as typed: "kick", or "ban"/"gag" with a length (30m, 2h, 7d, perm). Throws why not.
	/// </summary>
	public static SuperuserPunishmentStep ParseStep( string kind, string length )
	{
		var name = (kind ?? "").Trim().ToLowerInvariant();
		if ( name == "kick" ) return SuperuserPunishmentStep.Kick();
		if ( name != "ban" && name != "gag" ) throw new Exception( "An escalation kicks, bans or gags: kick, ban <length> or gag <length>." );
		var duration = SuperuserDuration.Parse( (length ?? "").Trim() );
		if ( duration is null ) throw new Exception( $"A {name} needs a length like 30m, 2h, 7d or perm." );
		return SuperuserPunishmentStep.Restrict( name == "ban" ? SuperuserModerationKind.Ban : SuperuserModerationKind.VoiceGag, duration );
	}

	/// <summary>A step as <see cref="ParseStep"/> reads it ("kick", "ban 7d", "gag perm"), for undo lines.</summary>
	public static string StepWords( SuperuserPunishmentStep step )
	{
		if ( step.Kind == SuperuserModerationKind.Kick ) return "kick";
		return SuperuserPunishmentStep.Noun( step.Kind ) + " " + step.Duration.Text();
	}

	// Through the file format: the copy holds exactly what a save would
	static SuperuserPunishmentSettings Copy( SuperuserPunishmentSettings settings )
		=> SuperuserPunishmentFormat.Read( SuperuserJson.Parse( SuperuserPunishmentFormat.Write( settings ).ToJsonString() ) );

	static SuperuserPunishmentSettings Rebuilt( SuperuserPunishmentSettings settings, SuperuserWarningPolicy warnings )
	{
		var copy = Copy( settings );
		var rebuilt = new SuperuserPunishmentSettings( copy.Limits, warnings );
		foreach ( var template in copy.Templates() ) rebuilt.AddTemplate( template );
		return rebuilt;
	}
}
