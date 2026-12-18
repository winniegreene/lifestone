using System.Globalization;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Travel;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>What the buff bot's lines since her portal tell say (<see cref="KojiPortalRule.Read"/>).</summary>
public enum KojiAnswerKind
{
    /// <summary>No answer to the tell yet.</summary>
    None,

    /// <summary>His gateway stands on the side she asked for (<see cref="BuffBotPortalWire.Up"/> or <see cref="BuffBotPortalWire.Standing"/>).</summary>
    Up,

    /// <summary>He refused by name (<see cref="BuffBotPortalWire.TryReadRefusal"/>).</summary>
    Refused,
}

/// <summary>The bot's answer to her portal tell, read from his lines.</summary>
/// <param name="Kind">The answer.</param>
/// <param name="Name">The portal's name, for <see cref="KojiAnswerKind.Up"/>.</param>
/// <param name="Seconds">The seconds the gateway stands, for <see cref="KojiAnswerKind.Up"/>.</param>
/// <param name="Refusal">Which refusal, for <see cref="KojiAnswerKind.Refused"/>.</param>
/// <param name="Text">The line that decided it.</param>
/// <param name="Busy">He said he is casting a round for another (<see cref="BuffBotWire.Busy"/>): the ask is kept and answered after it.</param>
/// <param name="Away">He said he is away for tapers (<see cref="BuffBotWire.AwayTell"/>) and not yet that he is back.</param>
public readonly record struct KojiAnswer(KojiAnswerKind Kind, string? Name = null, int Seconds = 0, BuffBotPortalRefusal? Refusal = null, string? Text = null, bool Busy = false, bool Away = false);

/// <summary>Whether a way out asks the bot for a portal, and the side; <see cref="Word"/> is the verdict's <c>koji=</c> when it does not.</summary>
/// <param name="Side">The side to ask for, or null: no ask.</param>
/// <param name="Word">The verdict's word for no ask (<c>no-way-in</c>, <c>not-in-town</c>, ...), or <c>asked</c>.</param>
/// <param name="Why">The reason, for the log.</param>
public readonly record struct KojiPortalChoice(BuffBotPortalSide? Side, string Word, string Why);

/// <summary>
/// Koji's portals on her way out (docs/autopilot-rules.md, "Koji's portals"; docs/session.md section 75, "Koji's portals"): the rules of the step with no session in them. The step itself is the rung change's
/// (<see cref="RungChangeStation"/>), the one way out by play that the ladder's hunt, an order, a quest's step and a trip all run, so every caller asks alike.
/// </summary>
public static class KojiPortalRule
{
    /// <summary>
    /// The weenie of the gateway a summon makes: ACE's <c>WeenieClassName.portalgateway</c> (WorldObject_Magic.cs, HandleCastSpell_PortalSummon), weenie 1955 "Gateway" by
    /// <c>SELECT class_Id, class_Name FROM ace_world.weenie WHERE class_Name = 'portalgateway'</c>.
    /// </summary>
    public const uint GatewayWcid = 1955;

    /// <summary>ACE places the gateway this far in front of the caster (HandleCastSpell_PortalSummon: <c>Location.InFrontOf(3.0f)</c>), in metres.</summary>
    public const double GatewayFrontMetres = 3.0;

    /// <summary>A gateway counts as his when it stands this near him, in metres: <see cref="GatewayFrontMetres"/> and a margin for his turn (Lifestone's own).</summary>
    public const double GatewayFindMetres = GatewayFrontMetres + 3.0;

    /// <summary>
    /// The seconds she waits for his answer to the tell (Lifestone's own bound, not yet measured live): his turn, one summon and his own wait for the gateway. A <see cref="BuffBotWire.Busy"/> line adds a whole round's
    /// allowance and an <see cref="BuffBotWire.AwayTell"/> line his time at the shop (<see cref="AnswerBound"/>).
    /// </summary>
    public const double AnswerSeconds = 30;

    /// <summary>The seconds after his answer for the gateway to be in view (Lifestone's own bound: ACE creates it before the cast's answer).</summary>
    public const double GatewaySeconds = 10;

    /// <summary>The asks a way out makes: the first and one named recovery (<c>recovery=ask-again</c>); then the ground's own way in.</summary>
    public const int Asks = 2;

    /// <summary>The verdict's word when the step took her through his gateway and she arrived where the way goes on.</summary>
    public const string Taken = "taken";

    /// <summary>The failure's name of an arrival where the ground's way does not go on from.</summary>
    public const string WrongLandblock = "koji-portal:wrong-landblock";

    /// <summary>The step is on when <c>--koji-portals</c> says so, else when her settings file's <c>koji_portals</c> does; off when neither is given.</summary>
    /// <param name="option">The command line's value, or null.</param>
    /// <param name="setting">The settings file's value, or null when no file was read.</param>
    public static bool On(bool? option, bool? setting) => option ?? setting ?? false;

    /// <summary>Whether this way out asks the bot for a portal: on, outward, the whole way (no <c>stop_at</c>), a ground that names one of his portals, in his landblock, and a plan that walks.</summary>
    /// <param name="on">The option.</param>
    /// <param name="ground">The ground.</param>
    /// <param name="direction">The rung change's direction.</param>
    /// <param name="landblock">Her landblock.</param>
    /// <param name="stopAt">The place the rung change stops at, or null.</param>
    /// <param name="plan">The plan from where she stands.</param>
    public static KojiPortalChoice Decide(bool on, HuntingGround ground, RungDirection direction, uint landblock, string? stopAt, RungPlan plan)
    {
        ArgumentNullException.ThrowIfNull(ground);
        ArgumentNullException.ThrowIfNull(plan);
        if (!on)
        {
            return new(null, "off", "koji_portals is off");
        }

        if (direction != RungDirection.Out)
        {
            return new(null, "home", "the way home takes no portal of his");
        }

        if (ground.WayIn is not { } side)
        {
            return new(null, "no-way-in", $"{ground.Key} names no portal of his ({KojiWayIn.Field} absent)");
        }

        if (stopAt is not null)
        {
            return new(null, "stop-at", $"the way out stops at {stopAt}, short of where his portal goes");
        }

        if (landblock != BuffBotWire.Landblock)
        {
            return new(null, "not-in-town", string.Create(CultureInfo.InvariantCulture, $"she stands in landblock 0x{landblock:X4}, not his (0x{BuffBotWire.Landblock:X4})"));
        }

        if (plan.Stop is not null || plan.Legs.Count == 0)
        {
            return new(null, "no-walk", $"the plan from here has nothing to walk (route {plan.RouteKey})");
        }

        if (plan.Legs[0].Kind == RungLegKind.PortalRecall)
        {
            return new(null, "recall", "the ground is tied and the plan recalls straight to it");
        }

        return new(side, "asked", $"{ground.Key} names his portal to his {BuffBotPortalWire.SideWord(side)} ({KojiWayIn.Field} {KojiWayIn.Word(side)}); the plan from here is route {plan.RouteKey}");
    }

    /// <summary>His answer to a tell asking for <paramref name="side"/>, read from his lines since the tell in order: the first gateway of that side or refusal decides; a gateway of the other side is not hers.</summary>
    /// <param name="said">His lines since the tell (<see cref="BuffBotRule.BotSaid"/>).</param>
    /// <param name="side">The side asked for.</param>
    public static KojiAnswer Read(IEnumerable<string> said, BuffBotPortalSide side)
    {
        ArgumentNullException.ThrowIfNull(said);
        var busy = false;
        var away = false;
        foreach (var text in said)
        {
            if (BuffBotPortalWire.TryReadUp(text, out var name, out var upSide, out var seconds) && upSide == side)
            {
                return new(KojiAnswerKind.Up, name, seconds, Text: text, Busy: busy, Away: away);
            }

            if (BuffBotPortalWire.TryReadRefusal(text, out var refusal))
            {
                return new(KojiAnswerKind.Refused, Refusal: refusal, Text: text, Busy: busy, Away: away);
            }

            busy |= text.Contains(BuffBotWire.Busy, StringComparison.Ordinal);
            if (text.Contains(BuffBotWire.AwayAnnouncement, StringComparison.Ordinal) || text.Contains(BuffBotWire.AwayTell, StringComparison.Ordinal))
            {
                away = true;
            }
            else if (text.Contains(BuffBotWire.BackAnnouncement, StringComparison.Ordinal))
            {
                away = false;
            }
        }

        return new(KojiAnswerKind.None, Busy: busy, Away: away);
    }

    /// <summary>The seconds she waits for his answer, given what he said so far: <see cref="AnswerSeconds"/>, a whole round of <c>all</c> after a busy line, his shop time after an away line.</summary>
    /// <param name="answer">What he said so far.</param>
    public static double AnswerBound(in KojiAnswer answer) =>
        AnswerSeconds + (answer.Busy ? BuffBotRule.AnswerSeconds(BuffBotWire.All) : 0) + (answer.Away ? BuffBotRule.AwaySeconds : 0);

    /// <summary>The longest <see cref="AnswerBound"/> can be: the wait's own bound.</summary>
    public static double MaxAnswerSeconds => AnswerSeconds + BuffBotRule.AnswerSeconds(BuffBotWire.All) + BuffBotRule.AwaySeconds;

    /// <summary>The refusal's word for the verdict and the log (<c>not-set</c>, <c>no-tie</c>, <c>low-mana</c>, <c>failed</c>).</summary>
    /// <param name="refusal">The refusal.</param>
    public static string RefusalWord(BuffBotPortalRefusal refusal) => refusal switch
    {
        BuffBotPortalRefusal.NotSet => "not-set",
        BuffBotPortalRefusal.NoTie => "no-tie",
        BuffBotPortalRefusal.LowMana => "low-mana",
        _ => "failed",
    };

    /// <summary>True when an ask that ended in <paramref name="miss"/> (a failure's name) is worth one more: not when she has left his landblock or ACE refused her level at the gateway.</summary>
    /// <param name="miss">The failure's name.</param>
    public static bool AskAgain(string miss) => miss is not (WrongLandblock or "koji-portal:gate" or "koji-portal:absent");

    /// <summary>
    /// Null when she arrived where the ground's way goes on: in its own landblocks, or in a travel place one of its routes starts from (<see cref="TravelRoutes.FirstAdmitted"/> plans from there). Else why not. Her client cannot
    /// read which portal he holds (his settings are his), so the arrival is the only check of where the gateway led.
    /// </summary>
    /// <param name="landblock">The landblock she arrived in.</param>
    /// <param name="ground">The ground.</param>
    /// <param name="routes">The travel file.</param>
    public static string? ArrivalRefusal(uint landblock, HuntingGround ground, TravelRoutes routes)
    {
        ArgumentNullException.ThrowIfNull(ground);
        ArgumentNullException.ThrowIfNull(routes);
        if (ground.Landblocks.Contains((ushort)landblock))
        {
            return null;
        }

        var starts = routes.RoutesFor(ground.Key).Select(r => r.Start).Distinct().ToList();
        if (routes.PlaceOf(RungRoute.Hex(landblock)) is { } place && starts.Contains(place.Key))
        {
            return null;
        }

        return string.Create(CultureInfo.InvariantCulture, $"landblock 0x{landblock:X4} is neither {ground.Key}'s ({string.Join(", ", ground.Landblocks.Select(l => RungRoute.Hex(l)))}) nor a place its routes start from ({string.Join(", ", starts)})");
    }

    /// <summary>The travel places the plan's portals take her through, in order, by their names: what his portal saves her (the HUD's words).</summary>
    /// <param name="plan">The plan.</param>
    /// <param name="routes">The travel file.</param>
    public static IReadOnlyList<string> Through(RungPlan plan, TravelRoutes routes)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(routes);
        var names = new List<string>();
        foreach (var leg in plan.Legs)
        {
            if (leg.Kind == RungLegKind.Hop && leg.Portal is { } portal && routes.PlaceOf(RungRoute.Hex(portal.DestLandblock)) is { } place && !names.Contains(place.Name))
            {
                names.Add(place.Name);
            }
        }

        return names;
    }
}
