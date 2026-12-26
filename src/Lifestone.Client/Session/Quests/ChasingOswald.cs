using Lifestone.Client.Session.Travel;

namespace Lifestone.Client.Session.Quests;

/// <summary>Chasing Oswald's one-time skill credit and encounter data from ACE World v0.9.296.</summary>
internal static class ChasingOswald
{
    public const string Key = "chasing-oswald";
    public const int MinimumLevel = 90;
    public const string LugianAccess = "ChasingOswaldDungeonFlag";
    public const string RuschkAccess = "ChasingOswaldRuschkIceHold";
    public const string PrisonAccess = "ChasingOswaldViamontPrison";
    public const string JournalGiven = "OswaldJournal";
    public const string Completed = "OswaldManualCompleted";

    public const uint AbhorrentJaw = 28727;
    public const uint RavenousJaw = 28718;
    public const uint InsatiableJaw = 28719;
    public const uint Huntsman = 29468;
    public const uint Warden = 29469;
    public const uint Chest = 29470;
    public const uint LugianCorpse = 29472;
    public const uint RuschkCorpse = 29473;
    public const uint Journal = 29474;
    public const uint Manual = 29475;
    public const uint AlvirreNote = 29476;
    public const uint VaretteOrders = 29477;
    public const uint WardenKey = 29480;
    public const uint LugianPortal = 29481;
    public const uint RuschkPortal = 29483;
    public const uint PrisonPortal = 29485;
    public const uint AbhorrentVault = 28806;
    public const uint AbhorrentEater = 28851;
    public const uint PlainsPortal = 30382;

    public static uint HeldJaw(Func<uint, bool> held) =>
        held(AbhorrentJaw) ? AbhorrentJaw : held(RavenousJaw) ? RavenousJaw : 0;

    public static QuestThing Item(uint wcid) => new(wcid, wcid switch
    {
        AbhorrentJaw => "Abhorrent Eater Jaw",
        RavenousJaw => "Ravenous Eater Jaw",
        AlvirreNote => "Note to Alvirre",
        VaretteOrders => "Varette's Orders",
        Journal => "Oswald's Prison Journal",
        Manual => "Seven Habits of Effective Adventurers",
        WardenKey => "Prison Warden's Key",
        _ => throw new ArgumentOutOfRangeException(nameof(wcid))
    });

    // Instance positions from landblock_instance. The prison's route uses the
    // shared walker, whose lever table already maps 0x7001E052 to 0x7001E058.
    public static QuestPlace At(uint wcid) => wcid switch
    {
        Huntsman => new(0x27EC0139, new(181.146f, 11.7057f, 80.005f), "Huntsman of Silyun"),
        Warden => new(0x001E019C, new(449.026f, -108.378f, -11.995f), "Royal Prison Warden"),
        Chest => new(0x001E019C, new(445.95f, -107.168f, -11.9875f), "Prison Warden's Chest"),
        LugianCorpse => new(0x001C02C3, new(270.546f, -521.278f, 30.005f), "Lugian Ice Tunnels corpse"),
        RuschkCorpse => new(0x001D01C6, new(20.6654f, -580.926f, 12.005f), "Ruschk Icehold corpse"),
        AbhorrentEater => new(0x02D40112, new(63.2811f, -100.122f, -95.995f), "Abhorrent Eater"),
        AbhorrentVault or PlainsPortal or LugianPortal or RuschkPortal or PrisonPortal => PortalPlace(Portal(wcid)),
        _ => throw new ArgumentOutOfRangeException(nameof(wcid))
    };

    private static QuestPlace PortalPlace(WorldPortal portal) => new(portal.Cell, portal.Origin, portal.Name);

    private static WorldPortal Portal(uint wcid) => WorldPortals.All.Single(portal => portal.Wcid == wcid);

    public static uint Drop(uint portal) => Portal(portal).DestCell;
}
