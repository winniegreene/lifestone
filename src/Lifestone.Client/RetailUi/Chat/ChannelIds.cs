namespace Lifestone.Client.RetailUi.Chat;

/// <summary>
/// The group channels (S05 chat-commands; docs/retail-ui.md section 21.2): <c>ChannelSystem::GetChannelID</c> (11.6096 0x005D0190) maps a command name to a channel id (ACE's <c>Channel</c>, the same
/// values), and <c>ChannelSystem::GetChannelName</c> (11.6096 0x005D0D20) names an id for the received lines.
/// </summary>
public static class ChannelIds
{
    /// <summary>Abuse.</summary>
    public const uint Abuse = 0x1;

    /// <summary>Admin.</summary>
    public const uint Admin = 0x2;

    /// <summary>Audit.</summary>
    public const uint Audit = 0x4;

    /// <summary>Advocate 1.</summary>
    public const uint Advocate1 = 0x8;

    /// <summary>Advocate 2.</summary>
    public const uint Advocate2 = 0x10;

    /// <summary>Advocate 3.</summary>
    public const uint Advocate3 = 0x20;

    /// <summary>Sentinel.</summary>
    public const uint Sentinel = 0x200;

    /// <summary>Help: <c>DoChannelCommand</c> (11.6096 0x00578270) never sends it.</summary>
    public const uint Help = 0x400;

    /// <summary>The fellowship.</summary>
    public const uint Fellow = 0x800;

    /// <summary>The vassals.</summary>
    public const uint Vassals = 0x1000;

    /// <summary>The patron.</summary>
    public const uint Patron = 0x2000;

    /// <summary>The monarch.</summary>
    public const uint Monarch = 0x4000;

    /// <summary>The co-vassals.</summary>
    public const uint CoVassals = 0x01000000;

    /// <summary>The allegiance broadcast.</summary>
    public const uint AllegianceBroadcast = 0x02000000;

    /// <summary>The fellowship broadcast (the server's lines only).</summary>
    public const uint FellowBroadcast = 0x04000000;

    /// <summary>The Celestial Hand society.</summary>
    public const uint SocietyCelestialHand = 0x08000000;

    /// <summary>The Eldrytch Web society.</summary>
    public const uint SocietyEldrytchWeb = 0x10000000;

    /// <summary>The Radiant Blood society.</summary>
    public const uint SocietyRadiantBlood = 0x20000000;

    /// <summary>The Olthoi channel.</summary>
    public const uint Olthoi = 0x40000000;

    /// <summary><c>GetChannelID</c>: the id of a channel name (case-blind), or 0.</summary>
    public static uint IdOf(string name) => name.ToLowerInvariant() switch
    {
        "allegiance" or "a" or "ab" => AllegianceBroadcast,
        "co-vassals" or "covassals" or "covassal" or "c" => CoVassals,
        "monarch" or "m" => Monarch,
        "patron" or "p" => Patron,
        "vassals" or "vassal" or "v" => Vassals,
        "fellowship" or "fellows" or "fellow" or "f" or "group" or "g" or "party" => Fellow,
        "av" or "av1" or "advocate" or "advocate1" => Advocate1,
        "av2" or "advocate2" => Advocate2,
        "av3" or "advocate3" => Advocate3,
        "abuse" => Abuse,
        "ad" or "admin" => Admin,
        "au" or "audit" => Audit,
        "help" => Help,
        "sent" or "sentinel" => Sentinel,
        "celestialhand" or "celhan" => SocietyCelestialHand,
        "eldrytchweb" or "eldweb" => SocietyEldrytchWeb,
        "radiantblood" or "radblo" => SocietyRadiantBlood,
        "olthoi" or "ol" => Olthoi,
        _ => 0,
    };

    /// <summary><c>GetChannelName</c>: the name of a channel id, <c>&lt;unknown&gt;</c> for one it lacks.</summary>
    public static string NameOf(uint channel) => channel switch
    {
        Abuse => "Abuse",
        Admin => "Admin",
        Audit => "Audit",
        Advocate1 => "Advocate 1",
        Advocate2 => "Advocate 2",
        Advocate3 => "Advocate 3",
        Sentinel => "Sentinel",
        Help => "Help",
        Fellow => "Fellowship",
        Vassals => "Vassals",
        Patron => "Patron",
        Monarch => "Monarch",
        CoVassals => "Co-vassals",
        AllegianceBroadcast => "Allegiance",
        FellowBroadcast => "FellowBroadcast",
        SocietyCelestialHand => "Celestial Hand",
        SocietyEldrytchWeb => "Eldrytch Web",
        SocietyRadiantBlood => "Radiant Blood",
        Olthoi => "Olthoi",
        _ => "<unknown>",
    };
}
