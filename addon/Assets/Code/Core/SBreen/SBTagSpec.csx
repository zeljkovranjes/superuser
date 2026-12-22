/// <summary>Only checked presentation fields cross the wire. An observation key never leaves the host.</summary>
public sealed class SBTagSpec
{
	public string Id;
	public string Surface;
	public string Kind;
	public string Subject = "";
	public string Point = "";
	public double Seconds;
	public double Height;
	public double Distance;

	public bool Valid()
	{
		if ( !SBParser.IsId( Id ) || !SBParser.IsId( Surface ) || !(Seconds >= 0.25 && Seconds <= 300.0 && Height >= -128.0 && Height <= 256.0 && Distance >= 32.0 && Distance <= 8192.0) ) return false;
		if ( Kind == "tag.world" ) return Subject == "" && SBGeometry.Single( Point ) is not null;
		return (Kind == "tag.player" || Kind == "tag.prop") && Point == "" && SuperuserSteamId.IsValid( Subject );
	}

	public static SBTagSpec Project( SBProgram program, string name, List<SBValue> args, string subject )
	{
		if ( args.Count < 3 || args.Count > 6 || program.Gui is null || !program.Gui.Surfaces.ContainsKey( args[1].Text ) ) return null;
		var surface = program.Gui.Surfaces[args[1].Text];
		if ( surface.Layer != (name == "tag.player" ? "nameplate" : "world") || surface.Cursor ) return null;
		if ( name == "tag.player" && (!args[2].IsPlayer || subject != args[2].Text) ) return null;
		var tag = new SBTagSpec { Id = args[0].Text, Surface = surface.Id, Kind = name, Subject = subject };
		if ( name == "tag.world" ) tag.Point = args[2].Text;
		tag.Seconds = args.Count > 3 ? SuperuserArgumentParser.ReadNumber( args[3].Text ) : 30.0;
		tag.Distance = args.Count > 4 ? SuperuserArgumentParser.ReadNumber( args[4].Text ) : 1500.0;
		tag.Height = args.Count > 5 ? SuperuserArgumentParser.ReadNumber( args[5].Text ) : name == "tag.player" ? 80.0 : name == "tag.prop" ? 8.0 : 0.0;
		return tag.Valid() ? tag : null;
	}

	public string Packet( double remaining )
	{
		var json = new JsonObject();
		json["id"] = JsonValue.Create( Id );
		json["surface"] = JsonValue.Create( Surface );
		json["kind"] = JsonValue.Create( Kind );
		json["subject"] = JsonValue.Create( Subject );
		json["point"] = JsonValue.Create( Point );
		json["seconds"] = JsonValue.Create( Math.Clamp( remaining, 0.25, Seconds ) );
		json["distance"] = JsonValue.Create( Distance );
		json["height"] = JsonValue.Create( Height );
		return "@" + json.ToJsonString();
	}

	public static SBTagSpec Read( JsonObject json )
	{
		var tag = new SBTagSpec();
		tag.Id = SuperuserJson.Text( json, "id", 48, "tag" );
		tag.Surface = SuperuserJson.Text( json, "surface", 48, "tag" );
		tag.Kind = SuperuserJson.Text( json, "kind", 16, "tag" );
		tag.Subject = SuperuserJson.Text( json, "subject", 20, "tag" );
		tag.Point = SuperuserJson.Text( json, "point", 32, "tag" );
		tag.Seconds = json["seconds"].GetValue<double>();
		tag.Distance = json["distance"].GetValue<double>();
		tag.Height = json["height"].GetValue<double>();
		return tag.Valid() ? tag : null;
	}
}
