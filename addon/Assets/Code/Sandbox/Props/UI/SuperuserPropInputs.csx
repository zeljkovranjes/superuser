/// <summary>
/// Breen cannot query Sandbox's internal SignalSystem or read SignalInput attributes. These IDs come from
/// Sandbox's SignalInput declarations and Wirebox (Workshop 3845705274) devices/* WireDefinePorts and
/// gates/gatecatalog.csx (input column only). The catalog looks up loaded component types, not addon names.
/// Never instantiate a device or assume a WireSandboxAdapter display name is the native signal ID.
/// </summary>
public static class SuperuserPropInputs
{
	public static string Declared( string device )
	{
		switch ( device )
		{
			case "WeaponControls": return "ShootInput,SecondaryInput";
			case "Physgun": return "ExtendInput,RetractInput";
			case "DynamiteEntity": return "Activate";
			case "EmitterEntity": return "ManualOn,ToggleInput,HoldInput";
			case "PointLightEntity": case "SpotLightEntity": return "On,Toggle,TurnOn,TurnOff";
			case "TVEntity": return "Display,On";
			case "HoverballEntity": return "Up,Down,Toggle";
			case "LengthConstraintEntity": return "Push,Pull,Toggle,Activate";
			case "MotorEntity": return "Forward,Reverse,Toggle";
			case "ThrusterEntity": return "Activate,Reverse";
			case "WheelEntity": return "Forward,Reverse,Brake,TurnLeft,TurnRight";
			case "WireDetonator": return "Trigger";
			case "WireExplosive": case "WireSimpleExplosive": return "Detonate";
			case "WireFreezer": return "Activate,Disable Collisions";
			case "WireGrabber": return "Grab,Strength,Range";
			case "WireNailer": return "Weld";
			case "WireLatch": return "Activate,Strength";
			case "WireGimbal": return "On,X,Y,Z,Target,Direction,Angle,AngleOffset";
			case "WireTeleporter": return "Jump,TargetPos,X,Y,Z,TargetAngle";
			case "WirePropSpawner": return "Spawn,Undo";
			case "WireVectorThruster": return "Mul,X,Y,Z,Vector";
			case "WireIgniter": return "A,Length,Extinguish";
			case "WireUser": return "Fire";
			case "WireTurret": return "Fire,Shoot";
			case "WireBeaconSensor": return "Target";
			case "WireAdvEntityMarker": return "Entity,Add Entity,Remove Entity,Clear Entities";
			case "WireDamageDetector": return "On,Entity,Reset";
			case "WireRelay": return "Switch";
			case "WireRadio": return "Channel";
			case "WireTwoWayRadio": return "A,B,C,D";
			case "WirePlug": case "WireSocket": return "A,B,C,D,E,F,G,H";
			case "WireRanger": return "Range";
			case "WireTargetFinder": return "Hold";
			case "WireSevenSegment": return "A,B,C,D,E,F,G,Digit";
			case "WireColorer": return "Fire,R,G,B,A,RGB";
			case "WireMaterializer": return "Paint,Length,Material";
			case "WireTrail": return "Set,Length,StartSize,EndSize,R,G,B,A";
			case "WireHoloEmitter": return "Active,X,Y,Z,Vector,Clear";
			case "WireCamController": return "Activated,Position,Angle,Direction,Distance,FOV,Parent";
			case "WireLever": return "SetValue,Min,Max";
			case "WireDynamicButton": return "Set";
			case "WireTextEntry": return "Block Input,Prompt";
			case "WireThruster": case "WireIndicator": case "WireHudIndicator": return "A";
			case "WireForcer": return "Force,OffsetForce,Velocity,Length";
			case "WireWeight": return "Weight";
			case "WireScreen": return "A,B";
			case "WireTextScreen": return "String,A,B,C,D";
			case "WireOscilloscope": return "X,Y,Pause";
			case "WireEyePod": return "Enable,Reset";
			case "WireSoundEmitter": return "A,Toggle,Volume,Pitch";
			case "WirePixel": return "Red,Green,Blue,PackedRGB";
			case "WireLight": return "On,Red,Green,Blue,RGB,Radius";
			case "WireLamp": return "On,Red,Green,Blue,FOV,Distance";
			case "WireGate": return "A,AddrRead,AddrReadX,AddrReadY,AddrWrite,AddrWriteX,AddrWriteY,Ang,B,C,Choice,Clear,Clk,Col,D,Data,Date,Decrement,Delay,E,End,Ent,Entity,F,From,G,GapTime,H,Hold,ID,In,Increment,Index,Max,Min,Name,Num,OffValue,Offset,OnValue,Path,Pitch,Position,PulseTime,R,Rate,Replacer,Reset,Return Angles,Return Position,Roll,Run,S,Sel,SlopeDescendTime,SlopeRaiseTime,Start,StartIndex,String,TickTime,Time,To,ToBeReplaced,Unit,Val,Value,Vec,While,X,Y,Yaw,Z";
		}
		return "";
	}
}
