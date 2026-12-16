using System.Globalization;
using DatReaderWriter.Enums;
using Lifestone.Data.Magic;
using Lifestone.ServerTools;

namespace Lifestone.Client.Session.BuffBot;

/// <summary>One portal the bot keeps: its side, the placed portal's weenie, and the name players ask for and are told.</summary>
/// <param name="Side">The side he turns to: left is his Primary tie, right his Secondary.</param>
/// <param name="Wcid">The placed portal's weenie, the one his tie names (ACE sets LinkedPortalOneDID or Two to it).</param>
/// <param name="Name">Its name for players.</param>
public sealed record KojiPortal(BuffBotPortalSide Side, uint Wcid, string Name);

/// <summary>
/// The bot's settings file (<see cref="FileName"/> in his folder, <c>key = value</c>, <c>#</c> starts a comment): the two portals he keeps. Each side is unset by default. A side with a problem is unset, and the problem is
/// logged loudly by the caller. docs/session.md section 171 has the keys.
/// </summary>
/// <param name="Left">The portal to his left, or null.</param>
/// <param name="Right">The portal to his right, or null.</param>
/// <param name="Problems">What the file got wrong, one line each.</param>
public sealed record KojiSettings(KojiPortal? Left, KojiPortal? Right, IReadOnlyList<string> Problems)
{
    /// <summary>The file's name in the bot's folder.</summary>
    public const string FileName = "koji-settings.txt";

    /// <summary>The left portal's weenie (<c>none</c>, empty or 0: unset).</summary>
    public const string LeftKey = "portal_left";

    /// <summary>The left portal's name for players.</summary>
    public const string LeftNameKey = "portal_left_name";

    /// <summary>The right portal's weenie.</summary>
    public const string RightKey = "portal_right";

    /// <summary>The right portal's name for players.</summary>
    public const string RightNameKey = "portal_right_name";

    /// <summary>No portals.</summary>
    public static KojiSettings None { get; } = new(null, null, []);

    /// <summary>The portal of a side, or null.</summary>
    /// <param name="side">The side.</param>
    public KojiPortal? Of(BuffBotPortalSide side) => side == BuffBotPortalSide.Left ? Left : Right;

    /// <summary>Both portals that are set.</summary>
    public IEnumerable<KojiPortal> Set => new[] { Left, Right }.OfType<KojiPortal>();

    /// <summary>The settings in one line, for the log.</summary>
    public string Describe() =>
        string.Join("; ", new[] { BuffBotPortalSide.Left, BuffBotPortalSide.Right }.Select(s => Of(s) is { } p
            ? string.Create(CultureInfo.InvariantCulture, $"{BuffBotPortalWire.SideWord(s)}: {p.Name} (portal weenie {p.Wcid})")
            : BuffBotPortalWire.SideWord(s) + ": none"));

    /// <summary>Reads the file's text; null (no file) is <see cref="None"/>.</summary>
    /// <param name="text">The file's text.</param>
    public static KojiSettings Parse(string? text)
    {
        if (text is null)
        {
            return None;
        }

        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var problems = new List<string>();
        var twice = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var n = 0;
        foreach (var raw in text.Split('\n'))
        {
            n++;
            var line = (raw.IndexOf('#', StringComparison.Ordinal) is var hash and >= 0 ? raw[..hash] : raw).Trim();
            if (line.Length == 0)
            {
                continue;
            }

            var eq = line.IndexOf('=', StringComparison.Ordinal);
            var key = eq < 0 ? line : line[..eq].Trim();
            if (eq < 0 || key is not (LeftKey or LeftNameKey or RightKey or RightNameKey))
            {
                problems.Add(string.Create(CultureInfo.InvariantCulture, $"line {n}: '{line}' is not one of {LeftKey}, {LeftNameKey}, {RightKey}, {RightNameKey} = value"));
                continue;
            }

            if (!values.TryAdd(key, line[(eq + 1)..].Trim()))
            {
                problems.Add(string.Create(CultureInfo.InvariantCulture, $"line {n}: {key} is set twice: its side stays unset"));
                twice.Add(key);
            }
        }

        KojiPortal? Side(BuffBotPortalSide side, string wcidKey, string nameKey)
        {
            if (twice.Contains(wcidKey) || twice.Contains(nameKey))
            {
                return null;
            }

            var w = values.GetValueOrDefault(wcidKey, string.Empty);
            var name = values.GetValueOrDefault(nameKey, string.Empty);
            if (w.Length == 0 || w.Equals("none", StringComparison.OrdinalIgnoreCase) || w == "0")
            {
                if (name.Length > 0)
                {
                    problems.Add($"{nameKey} is '{name}' but {wcidKey} is unset: the {BuffBotPortalWire.SideWord(side)} side stays unset");
                }

                return null;
            }

            if (!uint.TryParse(w, NumberStyles.None, CultureInfo.InvariantCulture, out var wcid))
            {
                problems.Add($"{wcidKey} = '{w}' is not a portal weenie number: the {BuffBotPortalWire.SideWord(side)} side stays unset");
                return null;
            }

            if (!BuffBotPortalWire.IsValidName(name))
            {
                problems.Add($"{nameKey} = '{name}' is not a name players can tell (a letter first, then letters, digits, spaces, ' and -, at most {BuffBotPortalWire.MaxNameLength}, not left or right): the {BuffBotPortalWire.SideWord(side)} side stays unset");
                return null;
            }

            return new KojiPortal(side, wcid, name);
        }

        var left = Side(BuffBotPortalSide.Left, LeftKey, LeftNameKey);
        var right = Side(BuffBotPortalSide.Right, RightKey, RightNameKey);
        if (left is not null && right is not null && string.Equals(left.Name, right.Name, StringComparison.OrdinalIgnoreCase))
        {
            problems.Add($"both sides are named '{left.Name}': a tell could not tell them apart, so both stay unset");
            (left, right) = (null, null);
        }

        return new KojiSettings(left, right, problems);
    }
}

/// <summary>What the bot makes of a portal tell before he casts: the portal to open, or the line he answers with instead.</summary>
/// <param name="Portal">The portal to open, or null.</param>
/// <param name="Answer">The line he tells instead, or null.</param>
/// <param name="Why">Why, for the log.</param>
public sealed record BotPortalCall(KojiPortal? Portal, string? Answer, string Why);

/// <summary>
/// The bot's portals: the spells (the world's spell table: Primary Portal Tie 47 and Secondary Portal Tie 2646; the summon lines Summon Primary Portal I to III 157, 158, 1637 and Summon Secondary Portal I to III 2648 to 2650;
/// <c>BotPortalDatTests</c> reads their names, school, power and lifetime from the dats), the summon level his skill casts, the facing, and the tell's verdict. Pure. docs/session.md section 172 has the rule.
/// </summary>
public static class BotPortals
{
    /// <summary>Primary Portal Tie: sets LinkedPortalOneDID (WorldObject_Magic.cs 1013-1018 @95ef426d). His left.</summary>
    public const uint PrimaryTie = 47;

    /// <summary>Secondary Portal Tie: sets LinkedPortalTwoDID (1019-1025). His right.</summary>
    public const uint SecondaryTie = 2646;

    /// <summary>
    /// ACE's portal gateway, the object a summon makes: weenie 1955, class <c>portalgateway</c>, name Gateway (a read-only SELECT of the world's <c>weenie</c> table; ACE <c>SummonPortal</c>, WorldObject_Magic.cs 1295-1320
    /// @95ef426d, creates it by that class name).
    /// </summary>
    public const uint GatewayWcid = 1955;

    /// <summary>ACE makes the gateway 3 m in front of the caster (<c>HandleCastSpell_PortalSummon</c>: <c>Location.InFrontOf(3.0f)</c>, WorldObject_Magic.cs 1263 @95ef426d).</summary>
    public const float GatewayFrontMetres = 3.0f;

    /// <summary>How near that point a new gateway must stand to be his: the turn's own error (<see cref="TurnToleranceDegrees"/> at 3 m is 0.3 m) and the server's position rounding, with room to spare.</summary>
    public const float GatewayMatchMetres = 1.5f;

    /// <summary>
    /// How long he waits for the gateway after his cast is confirmed: ACE creates it inside the cast's handling (<c>SummonPortal</c> then <c>EnterWorld</c>, the same action), so its CreateObject follows the cast's end
    /// in the same server tick; 5 s is the bound for the message to reach him.
    /// </summary>
    public const double GatewaySeconds = 5.0;

    /// <summary>How far his heading may stay from the side's before he casts, in degrees.</summary>
    public const float TurnToleranceDegrees = 5.0f;

    /// <summary>How long a turn may take before it fails by name: a bound, not a game number (a half turn back is the longest he makes); the live run's log has the real times.</summary>
    public const double TurnSeconds = 4.0;

    /// <summary>The tie spell of a side.</summary>
    /// <param name="side">The side.</param>
    public static uint TieSpell(BuffBotPortalSide side) => side == BuffBotPortalSide.Left ? PrimaryTie : SecondaryTie;

    /// <summary>The summon line of a side, lowest level first.</summary>
    /// <param name="side">The side.</param>
    public static IReadOnlyList<uint> SummonLine(BuffBotPortalSide side) => side == BuffBotPortalSide.Left ? [157u, 158u, 1637u] : [2648u, 2649u, 2650u];

    /// <summary>
    /// The highest summon of a side's line that <paramref name="skill"/> casts at <see cref="BuffBotSelf.MinCastChance"/> or better (ACE's chance, <see cref="BuffBotSelf.Chance"/>), each read from the spell table; throws by
    /// name when none does or the table lacks one.
    /// </summary>
    /// <param name="spells">The spell table.</param>
    /// <param name="side">The side.</param>
    /// <param name="skill">His Item Enchantment.</param>
    public static SpellInfo Summon(IReadOnlyDictionary<uint, SpellInfo> spells, BuffBotPortalSide side, uint skill)
    {
        ArgumentNullException.ThrowIfNull(spells);
        SpellInfo? best = null;
        foreach (var id in SummonLine(side))
        {
            var info = spells.TryGetValue(id, out var s) ? s : throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"TODO(m6-koji-portal-spell): the spell table has no spell {id}"));
            if (info.School != MagicSchool.ItemEnchantment || info.MetaSpellType != SpellType.PortalSummon)
            {
                throw new InvalidDataException($"TODO(m6-koji-portal-spell): {info.Name} ({id}) is {info.School} {info.MetaSpellType}, not an Item Enchantment portal summon");
            }

            if (BuffBotSelf.Chance(skill, info.Power) >= BuffBotSelf.MinCastChance && (best is null || info.Power > best.Power))
            {
                best = info;
            }
        }

        return best ?? throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"TODO(m6-koji-portal-skill): Item Enchantment {skill} casts no summon of the {BuffBotPortalWire.SideWord(side)} line at {BuffBotSelf.MinCastChance:P0}"));
    }

    /// <summary>The compass heading he faces for a side: his post's heading, a quarter turn left (−90) or right (+90), in [0, 360).</summary>
    /// <param name="postHeading">His post's heading (toward the lifestone, read live).</param>
    /// <param name="side">The side.</param>
    public static float SideHeading(float postHeading, BuffBotPortalSide side) => Wrap(postHeading + (side == BuffBotPortalSide.Left ? -90f : 90f));

    /// <summary>The smallest angle between two headings, in degrees.</summary>
    /// <param name="a">One heading.</param>
    /// <param name="b">The other.</param>
    public static float Off(float a, float b)
    {
        var d = Math.Abs(Wrap(a) - Wrap(b));
        return d > 180f ? 360f - d : d;
    }

    /// <summary>A heading in [0, 360).</summary>
    /// <param name="degrees">Any heading.</param>
    public static float Wrap(float degrees)
    {
        var d = degrees % 360f;
        return d < 0 ? d + 360f : d;
    }

    /// <summary>
    /// The verdict on a portal tell (check before the act): the list for no words; a side by its word or a portal by its name; refused by name when that side is unset, his tie there names another portal, its gateway still
    /// stands (told how long), or his mana is under the summon's base mana (ACE's cost before Mana Conversion, which only saves).
    /// </summary>
    /// <param name="words">The words after <c>portal</c>.</param>
    /// <param name="settings">His portals.</param>
    /// <param name="ties">His ties as ACE holds them (LinkedPortalOneDID, LinkedPortalTwoDID), or null when unread.</param>
    /// <param name="standingSeconds">The seconds a side's last gateway still stands, 0 when none.</param>
    /// <param name="mana">His mana now.</param>
    /// <param name="cost">The summon's base mana.</param>
    public static BotPortalCall Judge(string words, KojiSettings settings, (uint One, uint Two)? ties, Func<BuffBotPortalSide, int> standingSeconds, uint mana, Func<BuffBotPortalSide, uint> cost)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(standingSeconds);
        ArgumentNullException.ThrowIfNull(cost);
        var w = (words ?? string.Empty).Trim();
        if (w.Length == 0)
        {
            return new(null, BuffBotPortalWire.List(settings.Left?.Name, settings.Right?.Name), "the list");
        }

        BuffBotPortalSide side;
        if (w.Equals(BuffBotPortalWire.LeftWord, StringComparison.OrdinalIgnoreCase))
        {
            side = BuffBotPortalSide.Left;
        }
        else if (w.Equals(BuffBotPortalWire.RightWord, StringComparison.OrdinalIgnoreCase))
        {
            side = BuffBotPortalSide.Right;
        }
        else if (settings.Set.FirstOrDefault(p => p.Name.Equals(w, StringComparison.OrdinalIgnoreCase)) is { } named)
        {
            side = named.Side;
        }
        else
        {
            return new(null, BuffBotPortalWire.NotSetNamed(w, settings.Left?.Name, settings.Right?.Name), $"no portal is called '{w}'");
        }

        if (settings.Of(side) is not { } portal)
        {
            return new(null, BuffBotPortalWire.NotSet(side), $"the {BuffBotPortalWire.SideWord(side)} side is unset");
        }

        var tie = ties is not { } t ? 0u : side == BuffBotPortalSide.Left ? t.One : t.Two;
        if (tie != portal.Wcid)
        {
            return new(null, BuffBotPortalWire.NoTie(portal.Name), string.Create(CultureInfo.InvariantCulture, $"his {(side == BuffBotPortalSide.Left ? "Primary" : "Secondary")} tie is {(ties is null ? "unread" : tie.ToString(CultureInfo.InvariantCulture))}, not portal weenie {portal.Wcid}"));
        }

        if (standingSeconds(side) is var standing and > 0)
        {
            return new(null, BuffBotPortalWire.Standing(portal.Name, side, standing), string.Create(CultureInfo.InvariantCulture, $"its gateway still stands for {standing} s"));
        }

        var need = cost(side);
        if (mana < need)
        {
            return new(null, BuffBotPortalWire.LowMana(portal.Name, (int)mana, (int)need), string.Create(CultureInfo.InvariantCulture, $"mana {mana} under the summon's {need}"));
        }

        return new(portal, null, string.Create(CultureInfo.InvariantCulture, $"opens the {BuffBotPortalWire.SideWord(side)} portal to {portal.Name}"));
    }

    /// <summary>The tie check: null when ACE's tie of the portal's side names it, else why not (the kit's reason to tie, and a loud failure after a tie).</summary>
    /// <param name="portal">The portal.</param>
    /// <param name="one">LinkedPortalOneDID as read.</param>
    /// <param name="two">LinkedPortalTwoDID as read.</param>
    public static string? TieMismatch(KojiPortal portal, uint one, uint two)
    {
        ArgumentNullException.ThrowIfNull(portal);
        var held = portal.Side == BuffBotPortalSide.Left ? one : two;
        return held == portal.Wcid
            ? null
            : string.Create(CultureInfo.InvariantCulture, $"ACE's {(portal.Side == BuffBotPortalSide.Left ? "Primary" : "Secondary")} tie names portal weenie {held}, not {portal.Name}'s {portal.Wcid} (ties {one} and {two})");
    }
}
