/// <summary>Run via weaponprofile.sh. Only the host observations are supplied here;
/// the parser, VM budgets, buffers, scalar functions and submitted CSV are real.</summary>
public sealed class SBWeaponProfileScenario : SBHost
{
    SBProgram _program;
    SBBuffers _store = new SBBuffers();
    List<string> _errors = new List<string>();
    double _now = 59;
    bool _enabled;
    bool _optOut;
    bool _air;
    bool _blocked;
    string _who = "42";
    string _victim = "43";
    string _gun = "rifle";
    string _bone;
    string _point = "100,0,0";
    string _offset;
    int _ray;
    int _people = 2;
    double _yaw = 55;
    string _csv;
    bool _accept;

    SBValue Player( string id ) => new SBValue( "player", id );
    SBValue Text( string value ) => SBDataValue.Text( value );
    SBValue Number( double value ) => SBDataValue.Number( value );

    public override SBValue Call( string name, List<SBValue> args, Dictionary<string, SBValue> named )
    {
        if ( name == "training.enabled" ) return SBDataValue.Bool( _enabled );
        if ( name == "settings.training_opt_out" ) return SBDataValue.Bool( _optOut );
        if ( !_enabled || _optOut ) throw new Exception( "Observed outside consent: " + name );
        if ( name.StartsWith( "buffer." ) )
        {
            if ( !args[0].Text.StartsWith( "training:" ) ) throw new Exception( "Non-private buffer." );
            return _store.Call( name, args, _now );
        }
        if ( name.StartsWith( "text." ) ) return SBDataText.Call( name, args );
        if ( name.StartsWith( "math." ) ) return SBMath.Call( name, args );
        if ( name.StartsWith( "space." ) ) return SBSpaceValues.Call( name, args );
        if ( name == "training.key" ) return Text( _store.Key( (int)SuperuserArgumentParser.ReadInteger( args[0].Text ) ) );
        if ( name == "training.size" ) return SBDataValue.Int( _store.Size );
        if ( name == "server.clock" || name == "motion.at" ) return Number( _now );
        if ( name == "player.id" ) return Text( args[0].Text );
        if ( name == "observe.read" && args[1].Text == "maxHealth" ) return Text( "100" );
        if ( name == "motion.eye" ) return Text( args[0].Text == _who ? "0,0,0" : _point );
        if ( name == "motion.velocity" ) return Text( _air ? "130,0,15" : "0,0,0" );
        if ( name == "motion.read" ) return Text( args[1].Text == "body" ? "body-" + args[0].Text : args[1].Text == "mode" ? "walk" : "true" );
        if ( name == "motion.grounded" ) return SBDataValue.Bool( !_air );
        if ( name == "motion.pitch" ) return Number( 0 );
        if ( name == "motion.yaw" ) return Number( args.Count > 1 ? 0 : _yaw );
        if ( name == "motion.finite" || name == "sight.ray" ) return SBDataValue.Bool( true );
        if ( name == "sight.hit" ) return SBDataValue.Bool( _blocked );
        if ( name == "sight.player" || name == "sight.solid" ) return SBDataValue.Bool( false );
        if ( name == "sight.angle" ) return Number( Math.Abs( SuperuserArgumentParser.ReadNumber( args[1].Text ) - SuperuserArgumentParser.ReadNumber( args[3].Text ) ) );
        if ( name == "people.count" ) return SBDataValue.Int( _people );
        if ( name == "people.at" ) return Player( SuperuserArgumentParser.Whole( 42 + SuperuserArgumentParser.ReadInteger( args[0].Text ) ) );
        if ( name == "combat.active" ) return Text( _gun );
        if ( name == "combat.read" )
        {
            var field = args[1].Text;
            if ( field == "id" ) return Text( "internal:" + args[0].Text );
            if ( field == "kind" ) return Text( _gun == "rocket" ? "projectile" : "hitscan" );
            if ( field == "delay" ) return Text( "0.1" );
            if ( field == "pellets" ) return Text( _gun == "shotgun" ? "4" : "1" );
            if ( field == "damage" ) return Text( "20" );
            if ( field == "headMultiplier" ) return Text( "2" );
        }
        if ( name == "combat.hit" || name == "observe.detail" )
        {
            var field = args[0].Text;
            if ( field == "weapon" ) return Text( _gun );
            if ( field == "target" ) return Text( _victim );
            if ( field == "shooter" ) return Text( _who );
            if ( field == "bone" ) return Text( _bone );
            if ( field == "boneLocal" ) return Text( _offset );
            if ( field == "origin" ) return Text( "0,0,0" );
            if ( field == "position" ) return Text( _point );
            if ( field == "shot" ) return Text( "opaque-shot" );
            if ( field == "pelletIndex" ) return Text( SuperuserArgumentParser.Whole( _ray ) );
        }
        if ( name == "combat.tag" ) return SBDataValue.Bool( args[0].Text == "bullet" );
        throw new Exception( "Unexpected request: " + name );
    }

    void Put( string key, string value )
    {
        _store.Call( "buffer.push", new List<SBValue> { Text( "training:" + key + _who ), SBDataValue.Int( 1 ), Text( value ) }, _now );
    }

    void Event( string name, List<SBValue> args )
    {
        foreach ( var handler in _program.Events )
        {
            if ( handler.Name != name ) continue;
            if ( name == "motion.sample" && handler.Priority == -100 && _enabled && !_optOut )
            {
                var key = "training:tp" + _who;
                if ( _store.Call( "buffer.time", new List<SBValue> { Text( key ), SBDataValue.Int( 0 ) }, _now ).Text == Number( _now ).Text )
                {
                    _csv = _store.Ring( key ).At( 0 );
                    if ( _accept ) Put( "tok", _gun );
                    _store.Call( "buffer.clear", new List<SBValue> { Text( key ) }, _now );
                }
            }
            var locals = new Dictionary<string,SBValue>();
            for ( int i = 0; i < handler.Args.Count; i++ ) locals[handler.Args[i].Name] = args[i];
            SBVm.Run( handler, locals, this );
        }
    }
    void Fire() => Event( "combat.fired", new List<SBValue> { Player( _who ), Text( _gun ) } );
    void Sample() => Event( "motion.sample", new List<SBValue> { Player( _who ), Number( _now ) } );
    void Trace( string kind ) => Event( "observe.trace", new List<SBValue> { Player( _who ), Text( "0,0,0" ), Text( _point ), Text( kind ) } );
    void Hit( string bone, string offset )
    {
        _bone = bone;
        _offset = offset;
        Event( "combat.strike", new List<SBValue> { Player( _who ) } );
        Event( "observe.hurt", new List<SBValue> { Player( _victim ), Text( _who ), Number( 20 ) } );
    }
    void Death() => Event( "combat.died", new List<SBValue> { Player( _victim ), Text( _who ) } );

    string[] Snapshot( bool ack )
    {
        _accept = ack;
        _csv = "";
        Put( "ts", _gun );
        Sample();
        var fields = _csv.Split( ',' );
        if ( fields.Length != 101 ) throw new Exception( "Bad profile width: " + _csv );
        foreach ( var f in fields ) if ( !SuperuserArgumentParser.IsNumber( f ) ) throw new Exception( "Non-numeric field: " + f );
        return fields;
    }
    void Expect( bool ok, string reason ) { if ( !ok ) _errors.Add( reason + " | " + _csv ); }

    public List<string> Check( string script )
    {
        _program = SBCompiler.Compile( "module \"basicanticheat\" {} settings { training_opt_out:bool=false; }\n" + script );
        _program.Events.Sort( (a,b) => b.Priority.CompareTo( a.Priority ) );
        Fire(); Hit( "head", "1,0,0" ); Death(); Trace( "miss" ); Sample();
        _enabled = true; _optOut = true;
        Fire(); Hit( "head", "1,0,0" ); Death(); Trace( "miss" ); Sample();
        Expect( _store.Size == 0, "Disabled telemetry wrote buffers" );
        _optOut = false;
        _blocked = true; Sample(); _now = 59.1; _blocked = false; Sample();
        _now = 59.2; _air = true; Fire(); Hit( "Head", "1,2,3" );
        _now = 59.6; _air = false; _point = "500,0,0"; Hit( "spine_2", "-1,2,3" ); Fire(); Death();
        _now = 60.1; _point = "2000,0,0"; Fire(); Trace( "miss" );
        _now = 60.2; _people = 14;
        var a = Snapshot( false );
        Expect( a[0] == "3" && a[1] == "2" && a[2] == "50" && a[3] == "100" && a[4] == "100", "Rolling/moving hits" );
        Expect( a[5] == "100" && a[6] == "100" && a[7] == "0" && a[10] == "100", "Range and opening accuracy" );
        Expect( a[8] == "400" && a[9] == "400" && a[11] == "1" && a[12] == "1" && a[14] == "1" && a[16] == "200", "TTK, flick or streak" );
        Expect( a[17] == "3" && a[18] == "2" && a[19] == "1" && a[21] == "1" && a[28] == "2" && a[29] == "15.24" && a[30] == "167.7416", "Batch counts or distance moments" );
        Expect( a[31] == "1" && a[32] == "400" && a[33] == "160000" && a[34] == "1" && a[35] == "100" && a[36] == "10000", "TTK and reaction moments" );
        Expect( a[37] == "1" && a[48] == "1" && a[55] == "1" && a[57] == "0", "Wrong phase split" );
        Expect( a[64] == "2" && a[65] == "0" && a[66] == "4" && a[68] == "2" && a[69] == "8" && a[70] == "18" && a[98] == "-1", "Signed local moments" );
        Expect( a[73] == "3" && a[74] == "1" && a[75] == "1" && a[76] == "1" && a[77] == "100" && a[78] == "50", "Flick and visibility split" );
        var wire = new SBTrainingWire( new SuperuserRemoteText(), new string( 'a', 64 ), "", "" );
        var spec = new string( 'c', 64 ) + ",,";
        for ( var i = 0; i < 21; i++ ) spec += ",1";
        var frame = "500";
        for ( var i = 1; i < 42; i++ ) frame += ",0";
        var frames = frame;
        for ( var i = 1; i < 6; i++ ) frames += ";" + frame;
        var row = wire.Sample( 1000, _who, "flag", "snap", "1", frames, spec, _csv, "1" );
        Expect( row is not null && row.Contains( "\"profile\":[" + _csv + "]" ), "Wire rejected or altered profile" );
        _now = 60.3; var retry = Snapshot( true ); Expect( a.SequenceEqual( retry ), "Rejected submission consumed deltas" );
        _now = 60.4; var next = Snapshot( true );
        for ( var i = 17; i < 64; i++ ) Expect( next[i] == "0", "Replayed delta at " + i );
        Expect( next[89] == "1" && next[91] == "1", "Receipt cleared rolling statistics" );
        _people = 16; _now = 60.5; Sample();
        _now = 61; _victim = "44"; _yaw = 85; Fire(); Hit( "forearm_L", "" );
        _now = 61.1; var switched = Snapshot( true );
        Expect( switched[71] == "1400" && switched[72] == "30" && switched[23] == "1", "First switch and left arm" );
        Expect( switched[13] == "0.0625", "Paged server streak was not a complete mean" );
        _gun = "shotgun"; _now = 62; Fire(); Hit( "foot_R", "" ); Hit( "thigh_L", "" ); Hit( "custom", "" );
        _ray = 0; Trace( "head" ); _ray = 1; Trace( "miss" ); _ray = 2; _bone = "right_arm"; Trace( "limb" ); _ray = 3; Trace( "limb" );
        _now = 62.1; var multi = Snapshot( true );
        Expect( multi[0] == "1" && multi[18] == "1" && multi[25] == "1" && multi[26] == "1" && multi[27] == "1", "Damage records were counted as volleys" );
        Expect( multi[79] == "3" && multi[80] == "1" && multi[85] == "2" && multi[64] == "0", "Unreported offsets or lost pellet rays" );
        _now = 63; _gun = "rocket"; Fire(); Hit( "pelvis", "" ); Hit( "neck", "" );
        _now = 63.1; var unknown = Snapshot( true );
        Expect( unknown[1] == "-1" && unknown[15] == "-1" && unknown[18] == "-1" && unknown[20] == "1" && unknown[22] == "1" && unknown[79] == "-1", "Projectile accuracy invented or real parts dropped" );
        _gun = "rifle"; _who = "45"; _now = 64; Fire(); Hit( "hand_R", "" );
        _now = 64.1; var peer = Snapshot( false );
        Expect( peer[0] == "1" && peer[24] == "1" && peer[78] == "0" && SuperuserArgumentParser.ReadNumber( peer[12] ) == 0, "Shared a different player's history" );
        _now = 190;
        for ( var i = 0; i < 10; i++ ) Event( "motion.tick", new List<SBValue> { Number( _now ) } );
        for ( var i = 0; i < _store.Size; i++ ) Expect( !_store.Key( i ).StartsWith( "training:tw" ) || _store.Key( i ) == "training:twsweep", "Retained expired profile" );
        return _errors;
    }
}
