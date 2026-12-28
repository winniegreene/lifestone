using System.Numerics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Quests;

namespace Lifestone.Client.Session.Housing;

/// <summary>A placed world object a villa step walks to: its landblock_instance guid, its weenie, its name, its stored cell and its landblock-local point.</summary>
/// <param name="Guid">The landblock_instance guid.</param>
/// <param name="Wcid">The weenie class.</param>
/// <param name="Name">The name the server sends.</param>
/// <param name="Cell">The stored cell.</param>
/// <param name="Point">The landblock-local point.</param>
/// <param name="Generated">
/// M6 sprint (<c>m6-villa-agent-class</c>, docs/session.md section 148): true for a generator's child. Its landblock_instance_link row names a generator as its parent, and ACE makes a generator's links into generator profiles
/// (<c>WorldObject.ActivateLinks</c> calls <c>AddGeneratorLinks</c> for a generator, WorldObject_Links.cs 20-27 and WorldObject_Generators.cs 589-625 @95ef426d); a profile spawns it with a new dynamic guid
/// (GeneratorProfile.cs 252, <c>WorldObjectFactory.CreateNewWorldObject</c>, WorldObjectFactory.cs 353-355 and 369). So <see cref="Guid"/> is never sent: the step finds it by <see cref="Wcid"/> near <see cref="Point"/>.
/// A house's links (its guardian, its portal, its chests) are not a generator's: they keep their landblock_instance guids (ActivateLinks' own path, <c>new ObjectGuid(link.Guid)</c>, WorldObject_Links.cs 38).
/// </param>
public readonly record struct PlacedThing(uint Guid, uint Wcid, string Name, uint Cell, Vector3 Point, bool Generated = false);

/// <summary>A point a step arrives at (a portal's destination row).</summary>
/// <param name="Cell">The cell.</param>
/// <param name="Point">The landblock-local point.</param>
public readonly record struct HousePoint(uint Cell, Vector3 Point);

/// <summary>
/// One dwelling of a block (M6 villa): the house object, its guardian (the slumlord, where a player buys and pays and where <c>/house recall</c> lands: ACE <c>HandleActionTeleToHouse</c> teleports to
/// <c>house.SlumLord.Location</c>), the house portal inside it, the basement's arrival (the <c>house_portal</c> row of the house) and the basement's storage chests.
/// </summary>
/// <param name="HouseId">The house id (the <c>house_portal</c> rows' <c>house_Id</c>).</param>
/// <param name="House">The house object in the outdoor landblock.</param>
/// <param name="Guardian">The guardian (slumlord).</param>
/// <param name="HousePortal">The house portal inside the dwelling (into the basement).</param>
/// <param name="BasementArrival">Where the house portal lands (the house's <c>house_portal</c> row in the basement's landblock).</param>
/// <param name="Chests">The basement's storage chests (wcid 9687), the basement house object's linked children.</param>
/// <param name="PortalWalkTodo">
/// The named TODO of a walk from the guardian to the house portal that no plan reaches on the dats (<c>TownNetworkWalkDatTests.Villa</c> pins it), or null when the walk is planned and confirmed there: the storage trip runs only
/// for a house with null (<see cref="StorageTripStation.WalkEstablished"/>).
/// </param>
public sealed record VillaHouse(uint HouseId, PlacedThing House, PlacedThing Guardian, PlacedThing HousePortal, HousePoint BasementArrival, IReadOnlyList<PlacedThing> Chests, string? PortalWalkTodo = null);

/// <summary>A dwelling's price: the guardian's buy rows (create-list destination 16).</summary>
/// <param name="Pyreals">The money line (pyreals; trade notes pay it too).</param>
/// <param name="Writs">The Writs of Refuge.</param>
/// <param name="Lockpicks">The Crude Lockpicks.</param>
public readonly record struct HousePrice(long Pyreals, int Writs, int Lockpicks);

/// <summary>A block of dwellings that share one guardian weenie (and so one kind, price and level), in the order a purchase tries them (the nearest to Holtburg first).</summary>
/// <param name="Key">The block's key (the guardian weenie's class name).</param>
/// <param name="GuardianWcid">The guardian weenie.</param>
/// <param name="Type">The dwellings' kind (an apartment is exempt from the 15-day rule).</param>
/// <param name="Price">The purchase price.</param>
/// <param name="MinLevel">The guardian's MinLevel (PropertyInt 86).</param>
/// <param name="Houses">The dwellings a purchase tries, in order.</param>
public sealed record VillaBlock(string Key, uint GuardianWcid, Lifestone.Net.Messages.HouseType Type, HousePrice Price, int MinLevel, IReadOnlyList<VillaHouse> Houses);

/// <summary>
/// The villa's facts (M6 villa; cache/m6/villa/villa-facts.md and writ-caves.md, read-only SELECTs on ace_world and ACE's source @95ef426d), each checked against the pinned world SQL by <c>VillaFactsSqlTests</c>.
/// Facts only: no fight or kit number lives here (the owner's general rules, 2026-11-13).
/// </summary>
public static class VillaFacts
{
    /// <summary>Pyreal (the money line of a price; ACE's <c>HousePayment</c> takes trade notes for it too).</summary>
    public const uint PyrealWcid = WeenieIds.Pyreal;

    /// <summary>Writ of Refuge (stack 100, bonded).</summary>
    public const uint WritWcid = 11710;

    /// <summary>Crude Lockpick.</summary>
    public const uint LockpickWcid = 511;

    /// <summary>The villa's storage chest ("Storage").</summary>
    public const uint StorageWcid = 9687;

    /// <summary>The villa block's guardian, slumlordvilla1401-1440: its create list's buy rows (destination 16) are 2,000,000 pyreals, 5 writs and 1 Crude Lockpick, its rent rows (32) 100,000 pyreals and 2 writs; MinLevel 35.</summary>
    public const uint VillaGuardianWcid = 13080;

    /// <summary>The purchase price in pyreals (create-list row of 13080, destination 16, wcid 273).</summary>
    public const long PricePyreals = 2_000_000;

    /// <summary>The writs the purchase takes (destination 16, wcid 11710).</summary>
    public const int PriceWrits = 5;

    /// <summary>The lockpicks the purchase takes (destination 16, wcid 511).</summary>
    public const int PriceLockpicks = 1;

    /// <summary>The rent in pyreals (destination 32, wcid 273).</summary>
    public const long RentPyreals = 100_000;

    /// <summary>The writs the rent takes (destination 32, wcid 11710).</summary>
    public const int RentWrits = 2;

    /// <summary>The villa's MinLevel (PropertyInt 86 of 13080).</summary>
    public const int MinLevel = 35;

    /// <summary>
    /// The first instant the climber's account may buy anything but an apartment: at once. The server mod sets ACE's <c>house_15day_account</c> false at every start (the owner, 2026-11-16: the account age
    /// makes no sense here; server/mod/README.md, "A house needs no account age"), so no account waits. With <c>LIFESTONE_ACE_HOUSE_ACCOUNT_AGE=ace</c> on the server the 15 days return: pass
    /// <see cref="ClimberAccountOpensVillasRetail"/> instead (ACE's refusal line is also read by the buy, <c>HousePaymentTracker.AccountAgeLinePrefix</c>).
    /// </summary>
    public static readonly DateTimeOffset ClimberAccountOpensVillas = DateTimeOffset.MinValue;

    /// <summary>
    /// The climber's opening under retail's rule (the server's <c>LIFESTONE_ACE_HOUSE_ACCOUNT_AGE=ace</c>): ACE's <c>house_15day_account</c> (Player_House.cs:94) refuses an account younger than 15 days, and the
    /// climber's account was created 2026-11-09 22:51:38 UTC (ace_auth, read 2026-11-15), so 2026-11-24 22:51:38 UTC. Another account's date is the caller's to pass.
    /// </summary>
    public static readonly DateTimeOffset ClimberAccountOpensVillasRetail = new(2026, 11, 24, 22, 51, 38, TimeSpan.Zero);

    /// <summary>A storage chest's item slots (PropertyInt 6 ItemsCapacity of 9687).</summary>
    public const int ChestItems = 26;

    /// <summary>A storage chest's pack slots (PropertyInt 7 ContainersCapacity of 9687).</summary>
    public const int ChestPacks = 1;

    /// <summary>
    /// The block slumlordvilla1401-1440 (40 villas), three of its houses in the purchase's order. First housevilla1423 at Mire Hill (0xCB64, by the Town Network, Sawato and the Mire Hill Portal: the travel file's
    /// <c>network-to-sawato</c> and <c>sawato-to-mire-hill</c>). All 570 villas are one building, and the survey of every villa through the leg planner ranks 1423 first: its walk to the house portal plans (74.9 m), and it
    /// stands 346.1 m from the Incunabula Vault's entrance (cache/m6/villa/survey/survey.md). Then the two of landblock 0x9DAF, about 2.5 km WSW of Holtburg: housevilla1426, and housevilla1425, whose walk to the house portal
    /// no plan reaches. Each has its basement and two storage chests. <see cref="House1422"/> is not in this order: only a character that names it buys it. The other 36 are not listed (<c>TODO(villa-more-houses)</c>: a purchase
    /// that finds all three owned stops by that name).
    /// </summary>
    public static VillaBlock Block1401 { get; } = new(
        "slumlordvilla1401-1440",
        VillaGuardianWcid,
        Lifestone.Net.Messages.HouseType.Villa,
        new HousePrice(PricePyreals, PriceWrits, PriceLockpicks),
        MinLevel,
        [
            new VillaHouse(
                1423,
                new PlacedThing(0x7CB64052, 13047, "Villa", 0xCB640127, new Vector3(39.4607f, 36.9193f, 8.005f)),
                new PlacedThing(0x7CB64058, VillaGuardianWcid, "Villa", 0xCB640000, new Vector3(47.453f, 42.1666f, 8.005f)),
                new PlacedThing(0x7CB64056, 11730, "House Portal", 0xCB640137, new Vector3(35.6446f, 45.3793f, 3.205f)),
                new HousePoint(0x0389011F, new Vector3(20f, -50f, -5.995f)),
                [
                    new PlacedThing(0x70389000, StorageWcid, "Storage", 0x03890100, new Vector3(0.023f, -43.404f, -5.995f)),
                    new PlacedThing(0x70389001, StorageWcid, "Storage", 0x03890100, new Vector3(-3.608f, -39.98f, -5.995f)),
                ]),
            new VillaHouse(
                1426,
                new PlacedThing(0x79DAF03B, 13050, "Villa", 0x9DAF0127, new Vector3(133.117f, 32.6741f, 138.005f)),
                new PlacedThing(0x79DAF03A, VillaGuardianWcid, "Villa", 0x9DAF0000, new Vector3(138.04f, 24.5413f, 138.005f)),
                new PlacedThing(0x79DAF03C, 11730, "House Portal", 0x9DAF0137, new Vector3(141.923f, 36.4428f, 133.205f)),
                new HousePoint(0x038C011F, new Vector3(20f, -50f, -5.995f)),
                [
                    new PlacedThing(0x7038C000, StorageWcid, "Storage", 0x038C0100, new Vector3(0.023f, -43.404f, -5.995f)),
                    new PlacedThing(0x7038C001, StorageWcid, "Storage", 0x038C0100, new Vector3(-3.608f, -39.98f, -5.995f)),
                ]),
            new VillaHouse(
                1425,
                new PlacedThing(0x79DAF038, 13049, "Villa", 0x9DAF0112, new Vector3(115.626f, 138.524f, 144.005f)),
                new PlacedThing(0x79DAF037, VillaGuardianWcid, "Villa", 0x9DAF0000, new Vector3(97.4746f, 135.875f, 144.005f)),
                new PlacedThing(0x79DAF039, 11730, "House Portal", 0x9DAF0118, new Vector3(105.399f, 134.327f, 139.205f)),
                new HousePoint(0x038B011F, new Vector3(20f, -50f, -5.995f)),
                [
                    new PlacedThing(0x7038B000, StorageWcid, "Storage", 0x038B0100, new Vector3(0.023f, -43.404f, -5.995f)),
                    new PlacedThing(0x7038B001, StorageWcid, "Storage", 0x038B0100, new Vector3(-3.608f, -39.98f, -5.995f)),
                ],
                "TODO(villa-house-portal-walk): from the guardian the plan finds no path into the portal's room 0x9DAF0118, a floor 4.8 m under the guardian's"),
        ]);

    /// <summary>
    /// housevilla1422 at Mire Hill, 103.5 m from housevilla1423's guardian in the same landblock 0xCB64: its walk to the house portal plans at 74.8 m. The landblock's third villa, 1424, is not listed.
    /// </summary>
    public static VillaHouse House1422 { get; } = new(
        1422,
        new PlacedThing(0x7CB64051, 13046, "Villa", 0xCB640143, new Vector3(151.558f, 82.3296f, 14.005f)),
        new PlacedThing(0x7CB64059, VillaGuardianWcid, "Villa", 0xCB640000, new Vector3(144.579f, 77.8817f, 14.005f)),
        new PlacedThing(0x7CB64055, 11730, "House Portal", 0xCB640153, new Vector3(155.57f, 74.7372f, 9.205f)),
        new HousePoint(0x0388011F, new Vector3(20f, -50f, -5.995f)),
        [
            new PlacedThing(0x70388000, StorageWcid, "Storage", 0x03880100, new Vector3(0.023f, -43.404f, -5.995f)),
            new PlacedThing(0x70388001, StorageWcid, "Storage", 0x03880100, new Vector3(-3.608f, -39.98f, -5.995f)),
        ]);

    /// <summary>Every dwelling this file knows: the purchase's order, then <see cref="House1422"/>.</summary>
    public static IReadOnlyList<VillaHouse> Houses { get; } = [.. Block1401.Houses, House1422];

    private static readonly Dictionary<uint, VillaBlock> OneHouse = Houses.ToDictionary(h => h.HouseId, h => Block1401 with { Houses = [h] });

    /// <summary>What a character buys from: the block in its order, or the block with the one dwelling it wants, so that it buys that one or none.</summary>
    /// <param name="house">The wanted dwelling's id, one of <see cref="Houses"/> (the settings key <c>villa_house</c>), or null for any.</param>
    public static VillaBlock BlockFor(uint? house) => house is { } id ? OneHouse[id] : Block1401;

    /// <summary>The house of <paramref name="block"/> whose guardian is <paramref name="guardian"/>, or null.</summary>
    /// <param name="block">The block.</param>
    /// <param name="guardian">The guardian's guid.</param>
    public static VillaHouse? HouseOf(VillaBlock block, uint guardian) => (block ?? throw new ArgumentNullException(nameof(block))).Houses.FirstOrDefault(h => h.Guardian.Guid == guardian);

    /// <summary>
    /// The known house whose own cell is <paramref name="cell"/>, or null. Villas share a landblock (1422 and 1423 in 0xCB64, 1425 and 1426 in 0x9DAF), so an outdoor landblock names no house. The HouseData's position is the
    /// house object's (<c>House.GetHouseData</c>, House.cs 88-91 @95ef426d), and its cell is the stored one. A basement has a landblock of its own (house_portal), so each cell of it names its house.
    /// </summary>
    /// <param name="cell">The full cell id.</param>
    public static VillaHouse? HouseAt(uint cell) => Houses.FirstOrDefault(h => h.House.Cell == cell || h.BasementArrival.Cell >> 16 == cell >> 16);
}

/// <summary>The shop the Crude Lockpick is bought at (M6 villa; read-only SELECTs, writ-caves.md section 5).</summary>
public static class LockpickFacts
{
    /// <summary>
    /// The Merchant (weenie 1387, landblock_instance guid 0x7ABB3003, cell 0xABB30102, a cottage about 390 m east-south-east of Holtburg's lifestone): of the ten shop weenies that list the lockpick (create-list destination 4),
    /// the only placement within a walk of a town on the travel file; its row 68527 lists 511 unlimited. Holtburg itself has none.
    /// </summary>
    public static PlacedThing Merchant { get; } = new(0x7ABB3003, 1387, "Merchant", 0xABB30102, new Vector3(81.2478f, 107.194f, 65.205f));

    /// <summary>The Merchant's create-list row for the lockpick.</summary>
    public const long CreateListRow = 68527;

    /// <summary>The lockpick's Value (PropertyInt 19 of 511).</summary>
    public const int LockpickValue = 150;

    /// <summary>The Merchant's SellPrice (PropertyFloat 38 of 1387).</summary>
    public const double SellRate = 1.55;

    /// <summary>The catalog's price of one: ACE's <c>ceil(rate x Value - 0.1)</c> (as the scarab sellers' <c>PriceOf</c>): 233. The wire price wins when the shop says another.</summary>
    public static int CatalogPrice => (int)Math.Ceiling((SellRate * LockpickValue) - 0.1);
}

/// <summary>One minor elemental stone's cave (M6 villa, writ-caves.md): the fetch's quest file, the stone, its pick-up timer row and the travel edge whose drop the run starts from.</summary>
/// <param name="QuestKey">The fetch's quest file key.</param>
/// <param name="StoneWcid">The stone's weenie.</param>
/// <param name="StoneName">The stone's name.</param>
/// <param name="QuestRow">The stone's Quest string (the pick-up timer: one hour, max solves -1).</param>
/// <param name="StoneGuid">
/// The stone's landblock_instance guid. Each is a generator's child (landblock_instance_link: 0x7A66C010, 0x7BA60023, 0x7BDB400A and 0x7DD3400C, weenie 5085 <c>linkitemgen25seconds</c>; read-only SELECT, 2026-11-21), so the live
/// stone has a dynamic guid (<see cref="PlacedThing.Generated"/>'s rule) and no step looks it up by this guid: the quest station finds it by its weenie class (<c>QuestStepLeg.NearestFloor</c>).
/// </param>
/// <param name="StoneCell">The stone's cell.</param>
/// <param name="StonePoint">The stone's point.</param>
/// <param name="DropEdge">The travel edge (travel-routes.json) whose destination the run to the stone starts from.</param>
/// <param name="RouteTodo">The named TODO of a route no walk establishes yet (<c>TownNetworkWalkDatTests</c>: the hop or the run into the cave), or null when every walk of it is planned and confirmed on the dats.</param>
/// <param name="StandCell">The cell a body stands in at the stone's point when that is not <paramref name="StoneCell"/> (a point past its room's walls), or null.</param>
public sealed record StoneCave(string QuestKey, uint StoneWcid, string StoneName, string QuestRow, uint StoneGuid, uint StoneCell, Vector3 StonePoint, string DropEdge, string? RouteTodo = null, uint? StandCell = null)
{
    /// <summary>The weenie classes of the creatures that stand in the cave (its landblock's landblock_instance rows).</summary>
    public IReadOnlyList<uint> Guards { get; init; } = [];

    /// <summary>
    /// The most of them that one who walks in can have on him at once, by class: by their places and how far each sees (weenie_properties_float type 31, from which <c>Creature.AlertFriendly</c> wakes its kind too).
    /// </summary>
    public IReadOnlyList<(uint Wcid, int Count)> Together { get; init; } = [];
}

/// <summary>The writ run's facts (M6 villa; writ-caves.md): the four minor stones, the Agent of the Arcanum's give flow and Holtburg's Agent.</summary>
public static class WritFacts
{
    /// <summary>The Agent of the Arcanum (weenie 12050; 34 placed: landblock_instance, read-only SELECT on the world copy, 2026-11-21).</summary>
    public const uint AgentWcid = 12050;

    /// <summary>The stones one writ takes.</summary>
    public const int StonesPerWrit = 2;

    /// <summary>
    /// The Agent's Tell on the first stone of a pair: the stone's Give emote (category 6) runs UpdateQuest <c>MinorStoneWrit@n</c>; ACE strips the comment after '@' (<c>QuestManager.cs:496</c>), so all four stones share the
    /// quest <c>MinorStoneWrit</c> (max solves 1): without it the update stamps it and the QuestSuccess set (category 12) Tells this line (<c>EmoteManager.cs:1462-1487</c>).
    /// </summary>
    public const string FirstStoneLine = "Hand me another minor crystal like this one and I'll be able to reward you.";

    /// <summary>The Agent's Tell on the second stone: the quest cannot be solved again, so the QuestFailure set (category 13) gives one Writ of Refuge, Tells this line and erases <c>MinorStoneWrit</c>.</summary>
    public const string WritLine = "Here, take this as a reward.";

    /// <summary>
    /// Holtburg's Agent of the Arcanum (landblock_instance 0x7A9B4038, cell 0xA9B40172, 82.0 m east of the lifestone 0x7A9B404F at (81.330, 11.797), bearing 94 degrees, the same landblock). He is a generator's child
    /// (<see cref="PlacedThing.Generated"/>): landblock_instance_link makes 0x7A9B4038 the child of 0x7A9B4052, weenie 7923 <c>linkmonstergen3minutes</c> (its generator row: delay 180 s, init 1, max 1, where 4 Specific, so he
    /// stands at this point), read-only SELECTs on ace_world, 2026-11-21. The server sends him with a dynamic guid (runs 8 to 11: 0x800095FF, 0x8000A3D4, 0x8000C688, 0x80003ECD), and the hand-in finds him by his weenie class.
    /// The sign 0x7A9B403B beside him, named "Agent of the Arcanum " (weenie 12304 <c>arcanumagentsign</c>), is another weenie and is never taken for him.
    /// </summary>
    public static PlacedThing HoltburgAgent { get; } = new(0x7A9B4038, AgentWcid, "Agent of the Arcanum", 0xA9B40172, new Vector3(163.152f, 5.80392f, 94.005f), Generated: true);

    /// <summary>
    /// The four caves, the nearest run first from Holtburg's lifestone (the Shivering Stone's portal stands in Holtburg's place; the Stinging Stone's is the Facility Hub's; Smoldering and Sparking are two hops past the Network).
    /// A cave carries a <see cref="StoneCave.RouteTodo"/> while the dat walks pin its route (<c>TownNetworkWalkDatTests</c>, which checks each pin against this list): <see cref="WritRule.NextFetch"/> passes it by name until the walk
    /// is established. The Stinging route walks on the dats: the hub's Blackmire Temple portal (<c>FacilityHubWalkDatTests</c>, docs/session.md section 192.2) and the cave (<c>TownNetworkWalkDatTests.Villa</c>).
    /// </summary>
    public static IReadOnlyList<StoneCave> Caves { get; } =
    [
        // The world row files the Shivering Stone in the igloo's room 0xBDB40102 (SeenOutside), but its point lies 2.7 m past the room's floor polygon, on the land behind the igloo's inner wall: a body walks to it outdoors (land cell 0xBDB4002F), and ACE shows a
        // SeenOutside cell's objects to an outdoor player (ObjectMaint.GetVisibleObjects, Physics/Common/ObjectMaint.cs:350-354 @95ef426d).
        new("minor-shivering-stone", 6321, "Minor Shivering Stone", "shiveringstoneminor", 0x7BDB4001, 0xBDB40102, new Vector3(128.824f, 164.167f, 310.017f), "holtburg-to-wilderness", StandCell: 0xBDB4002F) { Guards = [14521], Together = [(14521, 8)] }, // Glacial Golem: sees 13 m; seven stand within that of the stone, the eighth 8.3 m from one of them
        new("minor-stinging-stone", 6319, "Minor Stinging Stone", "stingingstoneminor", 0x7BA60011, 0xBA600100, new Vector3(132.208f, 176.637f, -0.328499f), "facility-hub-to-blackmire") { Guards = [7106, 8429, 8430], Together = [(7106, 9), (8429, 2), (8430, 3)] }, // Sewer Rat, Mosswart Zealot, Mosswart Soul Trapper: a rat sees 22 m, and up to nine of the eleven see the mouth, where the Mosswarts stand
        new("minor-smoldering-stone", 6320, "Minor Smoldering Stone", "smolderingstoneminor", 0x7A66C000, 0xA66C0100, new Vector3(83.5479f, 141.65f, 16.8029f), "samsur-to-yinar") { Guards = [21164], Together = [(21164, 5)] }, // Gout: sees 20 m; the three at the mouth wake two of the room's four
        new("minor-sparking-stone", 6318, "Minor Sparking Stone", "sparkingstoneminor", 0x7DD34002, 0xDD340100, new Vector3(156.236f, 102.922f, 134.816f), "mayoi-to-west-villas") { Guards = [7128], Together = [(7128, 8)] }, // Sufut Zefir: sees 25 m; the farthest stands 24.0 m from the stone
    ];

    /// <summary>The four stones' weenies.</summary>
    public static IReadOnlySet<uint> StoneWcids { get; } = Caves.Select(c => c.StoneWcid).ToHashSet();
}
