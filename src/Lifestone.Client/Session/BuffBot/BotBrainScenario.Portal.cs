using System.Globalization;
using DatReaderWriter.Enums;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Data.Magic;
using Lifestone.Data.Motion;
using Lifestone.Data.World;
using Lifestone.ServerTools;

namespace Lifestone.Client.Session.BuffBot;

/// <summary>
/// The real bot's portals (docs/session.md section 172): his settings (<see cref="KojiSettings"/>), his ties read from ACE at the start, and the portal job a tell starts. Check, act, check: the verdict
/// (<see cref="BotPortals.Judge"/>), the turn to the side read back from his body, the summon's outcome, the new gateway in view near the point ACE makes it, the turn back, then the answer.
/// </summary>
public sealed partial class BotBrainScenario
{
    private const uint SummonFailedCode = 0x04A4; // ACE WeenieError.YouFailToSummonPortal
    private const uint MustLinkCode = 0x04A5; // ACE WeenieError.YouMustLinkToPortalToSummonIt

    private readonly Dictionary<BuffBotPortalSide, double> _gatewayUntil = [];
    private KojiSettings _portals = KojiSettings.None;
    private (uint One, uint Two)? _ties;
    private ToolHandle<PortalResult>? _tiesRead;
    private PortalJob? _portal;

    private sealed class PortalJob(uint caller, KojiPortal portal, SpellInfo summon, float face, float back)
    {
        public uint Caller { get; } = caller;

        public KojiPortal Portal { get; } = portal;

        public SpellInfo Summon { get; } = summon;

        public float Face { get; } = face;

        public float Back { get; } = back;

        public string Stage { get; set; } = "turn";

        public double Since { get; set; } = double.NaN;

        public bool Turning { get; set; }

        public ActionHandle? Handle { get; set; }

        public HashSet<uint> Before { get; set; } = [];

        public int Fizzles { get; set; }

        public string? Answer { get; set; }
    }

    private void PortalsBegin(IGameSessionView session)
    {
        _portals = KojiSettings.Parse(_files.LoadSettings());
        _log.Info(LogCategory, "portals: " + _portals.Describe());
        foreach (var problem in _portals.Problems)
        {
            _log.Warn(LogCategory, $"portals: {KojiSettings.FileName}: {problem}");
        }

        if (_portals.Set.Any())
        {
            _tiesRead = session.Tools.ReadPortalTies(ActionSource.Host);
        }
    }

    private void TiesRead()
    {
        if (_tiesRead is not { Outcome: { } outcome } read)
        {
            return;
        }

        _tiesRead = null;
        if (!outcome.Succeeded || read.Result is not { } ties)
        {
            _log.Error(LogCategory, $"portals: his ties could not be read ({outcome.Kind} {outcome.Detail}): every portal ask is answered as not tied until the next start");
            return;
        }

        _ties = (ties.TieOne, ties.TieTwo);
        foreach (var portal in _portals.Set)
        {
            if (BotPortals.TieMismatch(portal, ties.TieOne, ties.TieTwo) is { } why)
            {
                _log.Warn(LogCategory, $"portals: {why}: run --scenario=bot-create, whose kit ties it");
            }
        }

        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"portals: his ties are Primary {ties.TieOne}, Secondary {ties.TieTwo}"));
    }

    private int GatewaySecondsLeft(BuffBotPortalSide side, double now) =>
        _gatewayUntil.TryGetValue(side, out var until) && until > now ? (int)Math.Ceiling(until - now) : 0;

    /// <summary>The highest summon of a side's line in his book that his Item Enchantment, read live, casts at <see cref="BuffBotSelf.MinCastChance"/> or better, or null.</summary>
    private SpellInfo? Summon(IGameSessionView session, BuffBotPortalSide side)
    {
        var skill = Skill(session.State.Self.Qualities, MagicSchool.ItemEnchantment);
        return BotPortals.SummonLine(side)
            .Where(id => session.State.Self.Spellbook.Spells.ContainsKey(id))
            .Select(session.Spell)
            .OfType<SpellInfo>()
            .Where(s => BuffBotSelf.Chance(skill, s.Power) >= BuffBotSelf.MinCastChance)
            .MaxBy(s => s.Power);
    }

    private void StartPortal(IGameSessionView session, BuffBotAct act, double now)
    {
        var state = session.State;
        var mana = state.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxMana, out var m, out _) ? m : 0;
        var call = BotPortals.Judge(act.Text ?? string.Empty, _portals, _ties, side => GatewaySecondsLeft(side, now), mana, side => Summon(session, side)?.BaseMana ?? 0);
        _log.Info(LogCategory, $"portal: {Who(act.Player)} asks '{act.Text}': {call.Why}");
        if (call.Portal is not { } portal)
        {
            EndPortal(session, act.Player, call.Answer!, now);
            return;
        }

        if (Summon(session, portal.Side) is not { } summon)
        {
            EndPortal(session, act.Player, BuffBotPortalWire.Failed(portal.Name, "I cast no summon of it surely"), now, $"his book holds no summon of the {BuffBotPortalWire.SideWord(portal.Side)} line his Item Enchantment casts at {BuffBotSelf.MinCastChance:P0}");
            return;
        }

        if (LifestoneHeading(state, _post) is not { } back)
        {
            EndPortal(session, act.Player, BuffBotPortalWire.Failed(portal.Name, "I cannot see the lifestone to face"), now, $"no lifestone within {PlaceMetres:0} m of his post is in view");
            return;
        }

        var face = BotPortals.SideHeading(back, portal.Side);
        _portal = new PortalJob(act.Player, portal, summon, face, back) { Since = now };
        Stage = "portal";
        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"portal: the lifestone is at heading {back:0.0} from his post: he turns {BuffBotPortalWire.SideWord(portal.Side)} to {face:0.0} and casts {summon.Name} ({summon.Id}, power {summon.Power}, {summon.BaseMana} mana, {summon.PortalLifetime:0} s)"));
    }

    private void PortalStep(IGameSessionView session, double now)
    {
        var job = _portal!;
        var c = CultureInfo.InvariantCulture;
        var state = session.State;
        switch (job.Stage)
        {
            case "turn" or "back":
                var target = job.Stage == "turn" ? job.Face : job.Back;
                if (!job.Turning)
                {
                    if (!_host.Body.Placed || !_host.Body.Walker!.Controller.TurnToHeading(target))
                    {
                        Turned(session, job, now, false, "his body is not placed or not taking moves");
                        return;
                    }

                    job.Turning = true;
                    job.Since = now;
                    return;
                }

                var heading = PositionFrames.Heading(_host.Body.Walker!.Position.Orientation);
                if (BotPortals.Off(heading, target) <= BotPortals.TurnToleranceDegrees)
                {
                    _log.Info(LogCategory, string.Create(c, $"portal: faces {heading:0.0} ({(job.Stage == "turn" ? BuffBotPortalWire.SideWord(job.Portal.Side) : "the lifestone")}, asked {target:0.0}) after {now - job.Since:0.0} s"));
                    Turned(session, job, now, true, null);
                }
                else if (now - job.Since > BotPortals.TurnSeconds)
                {
                    Turned(session, job, now, false, string.Create(c, $"he faces {heading:0.0}, not {target:0.0}, after {BotPortals.TurnSeconds:0} s"));
                }

                return;
            case "cast":
                if (job.Handle is null)
                {
                    if (state.Self.Qualities.CombatMode != CombatModes.Magic)
                    {
                        job.Handle = session.Actions.SetCombatMode(CombatMode.Magic, ActionSource.Host);
                        job.Stage = "mode";
                        return;
                    }

                    job.Before = [.. Gateways(state).Select(g => g.Guid)];
                    job.Handle = session.Actions.Cast(job.Summon.Id, CastSource);
                    _log.Info(LogCategory, string.Create(c, $"portal: cast {job.Summon.Name} ({job.Summon.Id}){(job.Fizzles > 0 ? $", try {job.Fizzles + 1}" : string.Empty)}; {Vitals(state)}"));
                    return;
                }

                if (job.Handle.Outcome is not { } cast)
                {
                    return;
                }

                job.Handle = null;
                if (cast.Succeeded)
                {
                    job.Stage = "gateway";
                    job.Since = now;
                    return;
                }

                if (cast.Code == FizzleCode && ++job.Fizzles < MaxFizzlesPerLine)
                {
                    _log.Info(LogCategory, string.Create(c, $"portal: {job.Summon.Name} fizzled ({job.Fizzles} of {MaxFizzlesPerLine})"));
                    return;
                }

                job.Answer = cast.Code switch
                {
                    NoManaCode => BuffBotPortalWire.LowMana(job.Portal.Name, state.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxMana, out var mana, out _) ? (int)mana : 0, (int)job.Summon.BaseMana),
                    MustLinkCode => BuffBotPortalWire.NoTie(job.Portal.Name),
                    FizzleCode => BuffBotPortalWire.Failed(job.Portal.Name, "my spell fizzled"),
                    SummonFailedCode => BuffBotPortalWire.Failed(job.Portal.Name, "the summoning failed"),
                    _ => BuffBotPortalWire.Failed(job.Portal.Name, "my spell was refused"),
                };
                _log.Warn(LogCategory, string.Create(c, $"portal: {job.Summon.Name}: {cast.Kind} 0x{cast.Code:X4} {cast.Detail}"));
                Back(job, now);
                return;
            case "mode":
                if (job.Handle?.Outcome is not { } mode)
                {
                    return;
                }

                job.Handle = null;
                if (!mode.Succeeded)
                {
                    job.Answer = BuffBotPortalWire.Failed(job.Portal.Name, "I could not ready my magic");
                    _log.Warn(LogCategory, $"portal: the magic mode was refused: {mode.Kind} {mode.Detail}");
                    Back(job, now);
                    return;
                }

                job.Stage = "cast";
                return;
            case "gateway":
                if (state.Self.Position is not { } at)
                {
                    return;
                }

                var expected = Ahead(at, job.Face, BotPortals.GatewayFrontMetres);
                var fresh = Gateways(state).Where(g => !job.Before.Contains(g.Guid)).OrderBy(g => PositionFrames.Distance(g.At, expected)).FirstOrDefault();
                if (fresh.Guid != 0)
                {
                    var off = PositionFrames.Distance(fresh.At, expected);
                    if (off > BotPortals.GatewayMatchMetres)
                    {
                        _log.Warn(LogCategory, string.Create(c, $"portal: the gateway 0x{fresh.Guid:X8} stands {off:0.0} m from the point {BotPortals.GatewayFrontMetres:0} m to his {BuffBotPortalWire.SideWord(job.Portal.Side)} (more than {BotPortals.GatewayMatchMetres:0.0} m): ACE's view of his facing differs from his body's"));
                    }

                    var seconds = (int)Math.Round(job.Summon.PortalLifetime);
                    _gatewayUntil[job.Portal.Side] = now + job.Summon.PortalLifetime;
                    job.Answer = BuffBotPortalWire.Up(job.Portal.Name, job.Portal.Side, seconds);
                    _log.Info(LogCategory, string.Create(c, $"portal: the gateway 0x{fresh.Guid:X8} to {job.Portal.Name} stands {off:0.0} m from where ACE makes it, after {now - job.Since:0.0} s; it lasts {seconds} s"));
                    Back(job, now);
                }
                else if (now - job.Since > BotPortals.GatewaySeconds)
                {
                    job.Answer = BuffBotPortalWire.Failed(job.Portal.Name, "no gateway appeared");
                    _log.Error(LogCategory, string.Create(c, $"portal: {job.Summon.Name} was confirmed but no new gateway (weenie {BotPortals.GatewayWcid}) came into view in {BotPortals.GatewaySeconds:0} s"));
                    Back(job, now);
                }

                return;
        }
    }

    private void Turned(IGameSessionView session, PortalJob job, double now, bool ok, string? why)
    {
        job.Turning = false;
        if (job.Stage == "turn")
        {
            if (ok)
            {
                job.Stage = "cast";
                return;
            }

            job.Answer = BuffBotPortalWire.Failed(job.Portal.Name, "I could not turn to it");
            _log.Warn(LogCategory, "portal: the turn failed: " + why);
            Back(job, now);
            return;
        }

        if (!ok)
        {
            _log.Warn(LogCategory, "portal: the turn back to the lifestone failed: " + why);
        }

        _portal = null;
        EndPortal(session, job.Caller, job.Answer ?? BuffBotPortalWire.Failed(job.Portal.Name, "TODO(m6-koji-portal-answer): no answer was made"), now);
    }

    private static void Back(PortalJob job, double now)
    {
        job.Stage = "back";
        job.Turning = false;
        job.Since = now;
    }

    private void EndPortal(IGameSessionView session, uint caller, string answer, double now, string? why = null)
    {
        if (why is not null)
        {
            _log.Warn(LogCategory, "portal: " + why);
        }

        Tell(session, caller, answer);
        Stage = "idle";
        Do(session, _desk.PortalEnded(now), now);
    }

    private static IEnumerable<(uint Guid, CellFrame At)> Gateways(GameState state) =>
        state.Objects.All
            .Where(o => o.Weenie.WeenieClassId == BotPortals.GatewayWcid && o.Position is not null)
            .Select(o => (o.Guid, o.Position!.Value));

    /// <summary>The point <paramref name="metres"/> ahead of <paramref name="at"/> along the compass heading <paramref name="heading"/> (0 north, +Y; 90 east, +X), in its cell's frame.</summary>
    private static CellFrame Ahead(CellFrame at, float heading, float metres)
    {
        var r = heading * MathF.PI / 180f;
        var o = at.Origin;
        return at with { Frame = at.Frame with { Origin = new System.Numerics.Vector3(o.X + (metres * MathF.Sin(r)), o.Y + (metres * MathF.Cos(r)), o.Z) } };
    }
}
