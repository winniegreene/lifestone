using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Animation;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Quests;

/// <summary>The quest for a blank gem from Sir Bellas in the Augmentation Realm.</summary>
public static class BellasAugmentation
{
    public const string Key = "bellas-augmentation-gem";
    public const int MinLevel = 125;
    public const int CooldownSeconds = 518400;
    public const uint Jaw = 28719;
    public const uint Gem = 29295;
    public const string AccessStamp = "AugmentationProvingGroundAccess";
    public const string GemStamp = "AugmentationBlankGemAcquired";

    // Saved just before the boss room. A new solve and an inventory increase
    // distinguish a resumed pickup from a blank already in the pack.
    internal sealed record Pickup(int Gems, int Solves)
    {
        internal bool ProvedBy(int gems, QuestResult stamp) => gems > Gems && Advanced(stamp);
        internal bool Advanced(QuestResult stamp) => stamp.Held && stamp.Completions > Solves;
    }

    // ACE World v0.9.296: landblock_instance and portal position type 2.
    internal sealed record Portal(uint Wcid, QuestPlace Origin, uint Drop);

    internal static readonly Portal Network = new(43065, new(0xA9B40003, new(14.3926f, 55.6124f, 78.198f), "Town Network"), 0x00070143);
    internal static readonly Portal Eastwatch = new(42839, new(0x0007016B, new(86.513f, -170.055f, -.063f), "Eastwatch"), 0x49F00013);
    internal static readonly Portal FiunOutpost = new(42999, new(0x0007012C, new(53.8f, -170.018f, -.063f), "Fiun Outpost"), 0x38F7001B);
    internal static readonly Portal Vault = new(28808, new(0x43F9001A, new(78.639f, 26.0241f, 9.13795f), "Insatiable Vault"), 0x00960321);
    internal static readonly Portal Upper = new(30061, new(0x44F60022, new(110.982f, 25.4876f, 354.566f), "Augmentation Realm Upper Level"), 0x006D0413);
    internal static readonly Portal Lower = new(28711, new(0x006D021F, new(376.122f, -240.14f, -41.995f), "Augmentation Realm Lower Level"), 0x007D0268);
    internal static readonly Portal Main = new(30058, new(0x007D012F, new(196.472f, -339.91f, -29.995f), "Augmentation Realm Main Level"), 0x00560261);
    internal static readonly QuestPlace EaterRoom = new(0x00960142, new(79.7701f, -27.5898f, -113.995f), "Insatiable Eater jaw room");
    internal static readonly QuestPlace RehlyunPlace = new(0x38F7000B, new(36.701f, 51.1241f, -.08952f), "Fiun Rehlyun");
    internal static readonly QuestPlace BellasRoom = new(0x00560124, new(150.013f, -9.32359f, -34.295f), "Sir Bellas");
    // The boss stands on a raised centre. Approach from the floor at his doorway.
    internal static readonly QuestPlace BellasApproach = new(0x00560115, new(140, -11, -36), "Sir Bellas's west doorway");
    // The dungeon-leg planner proves this descent and the runner checks fall damage before release.
    internal static readonly QuestPlace MainLanding = new(0x00560122, new(136.20001f, -210, -35.995f), "Main Level shaft landing");
    // The summit's walkable component touches the Eastwatch approach here, with
    // a slope seam between them. Normal running jumps land inside the summit component.
    internal static readonly PilotLeg Ridge = new(PilotLegKind.RunningJump, "Augmentation Realm west ridge",
        0x42F60029, new(143.5f, 0.5f, 277.625f), 0x42F60031, new(146.65613f, 2.6565971f, 280.8827f))
    {
        Heading = Vector2.Normalize(new(3, 2))
    };
    internal static readonly QuestPlace RidgeFoot = new(Ridge.FromCell, Ridge.Start, "Augmentation Realm ridge takeoff");
    internal static readonly QuestPlace RidgeLanding = new(Ridge.ToCell, Ridge.Landing, "Augmentation Realm ridge landing");
    // This opening starts inside its floor cell rather than at an upright door.
    // The existing movement proof lands on 0x007D01DD with Run and Jump 200.
    internal static readonly PilotLeg LowerDescent = new(PilotLegKind.Drop, "Augmentation Realm Lower Level shaft",
        0x007D01F8, new(70, -63.2f, -5.995f), 0x007D01DD, new(70.00001f, -57.218525f, -11.995001f));
    internal static readonly QuestPlace LowerLanding = new(LowerDescent.ToCell, LowerDescent.Landing, "Lower Level shaft landing");
    // The east-west bridge crosses six metres above the approach corridor.
    // Pass under it, then take the two flights in the west corner to get on top.
    internal static readonly QuestPlace RampFoot = new(0x007D0192, new(-2.5f, -126.5f, -17.995f), "Lower Level west ramp");
    internal static readonly QuestPlace RampTop = new(0x007D01C1, new(6.2f, -117, -11.995f), "Lower Level west landing");
    internal static readonly IReadOnlyList<CellFrame> WestRamp = [
        new(RampFoot.Cell, new AcFrame(RampFoot.Point!.Value, Quaternion.Identity)),
        new(0x007D0191, new AcFrame(new(-2.5f, -121, -15.84f), Quaternion.Identity)),
        new(0x007D0191, new AcFrame(new(-2.5f, -117, -14.69f), Quaternion.Identity)),
        new(0x007D0191, new AcFrame(new(1.1f, -117, -13.69f), Quaternion.Identity)),
        new(0x007D01BD, new AcFrame(new(4.1f, -117, -12.35f), Quaternion.Identity)),
        new(RampTop.Cell, new AcFrame(RampTop.Point!.Value, Quaternion.Identity))
    ];
    internal const uint EaterWcid = 28848;
    internal const uint RehlyunWcid = 28698;
    internal const uint BellasWcid = 28716;
    internal static readonly QuestThing JawItem = new(Jaw, "Insatiable Eater Jaw");
    internal static readonly QuestThing GemItem = new(Gem, "Blank Augmentation Gem");
}
