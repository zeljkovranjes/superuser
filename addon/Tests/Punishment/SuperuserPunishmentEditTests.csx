/// <summary>
/// Owners' edits of the punishment rules return new rules and leave the old ones as they were (so the edit can be
/// journaled first): an escalation at the same points replaces the old one, expiry keeps the ladders, a cleared limit
/// is gone only from the copy.
/// </summary>
public static class SuperuserPunishmentEditTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		var rules = SuperuserDefaultPunishment.Create();

		var replaced = SuperuserPunishmentEdit.WithEscalation( rules, 5, SuperuserPunishmentStep.Kick() );
		var steps = replaced.Warnings.Steps();
		Check( failures, "an escalation at the same points replaces the old one", steps.Count == 2 && steps[1].Threshold == 5
			&& steps[1].Punishment.Kind == SuperuserModerationKind.Kick && SuperuserPunishmentEdit.EscalationAt( rules, 5 ).Kind == SuperuserModerationKind.Ban );
		Check( failures, "none removes an escalation", SuperuserPunishmentEdit.WithEscalation( rules, 3, null ).Warnings.Steps().Count == 1 );

		var expiry = SuperuserPunishmentEdit.WithExpiry( rules, 7 );
		Check( failures, "expiry keeps the escalation and the templates", expiry.Warnings.ExpireAfterDays == 7 && expiry.Warnings.Steps().Count == 2
			&& expiry.Templates().Count == rules.Templates().Count && rules.Warnings.ExpireAfterDays == SuperuserPunishmentSettings.DefaultWarningExpireDays );

		var cleared = SuperuserPunishmentEdit.WithLimit( rules, "moderator", SuperuserModerationKind.Ban, null );
		Check( failures, "a cleared limit is gone from the copy only", cleared.Limits.Limit( "moderator", SuperuserModerationKind.Ban ) is null
			&& rules.Limits.Limit( "moderator", SuperuserModerationKind.Ban ) is not null );

		var template = SuperuserPunishmentEdit.ParseTemplate( "spam", "30|Repeated Chat Spam|warn 2|Gag  1H|kick|ban 7d" );
		var withSpam = SuperuserPunishmentEdit.WithTemplate( rules, template, true );
		var data = new SuperuserData();
		var change = SuperuserEvasionChanges.Punishment( withSpam );
		Check( failures, "the template change applies", SuperuserEvasionChanges.Apply( change, data ) is null );
		var loaded = data.Punishment;
		var spam = loaded.Template( "spam" );
		Check( failures, "the whole punishment ladder and mixed-case reason survive saving", spam.Reason == "Repeated Chat Spam"
			&& spam.ForgetAfterDays == 30 && spam.StepFor( 1 ).Points == 2 && spam.StepFor( 2 ).Text() == "gag for 1h"
			&& spam.StepFor( 3 ).Kind == SuperuserModerationKind.Kick && spam.StepFor( 4 ).Text() == "ban for 1w" );
		var withoutSpam = SuperuserPunishmentEdit.WithTemplate( loaded, spam, false );
		Check( failures, "template edits do not mutate the journal's source", rules.Template( "spam" ) is null
			&& withoutSpam.Template( "spam" ) is null && loaded.Template( "spam" ) is not null );
		Check( failures, "a wrapped window or points count and unexpected step data are refused",
			InvalidTemplate( "4294967296|Spam|kick" ) && InvalidTemplate( "1|Spam|warn 4294967297" )
			&& InvalidTemplate( "1|Spam|kick 1h" ) && InvalidTemplate( "1|Spam|ban 1d extra" ) && InvalidTemplate( "1|Spam|kick|bad" ) );

		var step = SuperuserPunishmentEdit.ParseStep( "gag", "perm" );
		Check( failures, "a typed step reads back as typed", SuperuserPunishmentEdit.StepWords( step ) == "gag perm" && Refused( "warn", "1d" ) && Refused( "ban", "soon" ) );
		return failures;
	}

	static bool InvalidTemplate( string detail )
	{
		try
		{
			SuperuserPunishmentEdit.ParseTemplate( "spam", detail );
			return false;
		}
		catch ( Exception )
		{
			return true;
		}
	}

	static bool Refused( string kind, string length )
	{
		try
		{
			SuperuserPunishmentEdit.ParseStep( kind, length );
			return false;
		}
		catch ( Exception )
		{
			return true;
		}
	}

	static void Check( List<string> failures, string what, bool ok )
	{
		if ( !ok ) failures.Add( "PunishmentEdit: " + what );
	}
}
