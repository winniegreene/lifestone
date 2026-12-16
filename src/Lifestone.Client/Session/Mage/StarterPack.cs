namespace Lifestone.Client.Session.Mage;

/// <summary>
/// The burden of the climber's pack as ACE creates it: Jump's gear, the Aluvian letter, and War Magic's and Life Magic's gear
/// (<c>starterGear.json</c>; ACE PlayerFactory.cs 224-320 @95ef426d). A stackable weenie merges into one stack, a wand does not (two wands).
/// Units come from one SELECT: <c>SELECT p.object_Id, p.value FROM ace_world.weenie_properties_int p WHERE p.type = 5 AND p.object_Id IN (166, 5084, 33613, 259, 20646, 30988, 12748, 15270, 15271, 691, 20631, 273)</c>
/// (EncumbranceVal). The live read of the same units: Winnie's Foci 400 each and 92 Prismatic Tapers = 552 in <c>ace_shard.biota_properties_int</c> type 5.
/// The Pathwarden carry gate itself reads each piece's own appraisal (<c>PathwardenStation</c>), never this table.
/// </summary>
public static class StarterPack
{
    public sealed record Line(uint Wcid, string Name, int Count, int UnitBurden)
    {
        public int Burden => Count * UnitBurden;
    }

    public static IReadOnlyList<Line> Lines { get; } =
    [
        new(166, "Sack", 1, 15),
        new(5084, "Calling Stone", 1, 5),
        new(33613, "Pathwarden Token", 1, 10),
        new(259, "Bread", 1, 35),
        new(20646, "Ust", 1, 10),
        new(30988, "Letter From Home", 1, 5),
        new(273, "Pyreal", 10_000, 0),
        new(12748, "Training Wand", 2, 50),
        new(15270, "Foci of Verdancy", 1, 400),
        new(15271, "Foci of Strife", 1, 400),
        new(691, "Lead Scarab", 10, 4),
        new(GearKit.PrismaticTaperWcid, "Prismatic Taper", 50, GearKit.PrismaticTaperBurden),
    ];

    public static int Burden => Lines.Sum(l => l.Burden);
}
