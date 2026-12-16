using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Session;
using Lifestone.ServerTools;

namespace Lifestone.Client.Session.BuffBot;

/// <summary>
/// One portal tie of the kit (<see cref="BotKitStepKind.Tie"/>), check, act, check: the mod's <c>portal tie</c> gives the tie in place, with no teleport and no cast, then the ties are read back and checked
/// (<see cref="BotPortals.TieMismatch"/>, a mismatch fails loudly). Every wait is <see cref="SettleSeconds"/>, named in its failure. docs/session.md section 172.
/// </summary>
public sealed class BotTieRun
{
    /// <summary>How long the server's answer to a request may take, in seconds on the session clock: the brain's own place bound.</summary>
    public const double SettleSeconds = BotBrainScenario.PlaceSettleSeconds;

    private readonly KojiPortal _portal;
    private readonly ILogSink _log;
    private readonly string _category;
    private string _stage = "grant";
    private double _since = double.NaN;
    private ActionHandle? _handle;

    /// <summary>A tie of <paramref name="portal"/>.</summary>
    /// <param name="portal">The portal to tie.</param>
    /// <param name="log">Where it logs.</param>
    /// <param name="category">The log category.</param>
    public BotTieRun(KojiPortal portal, ILogSink log, string category)
    {
        _portal = portal ?? throw new ArgumentNullException(nameof(portal));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _category = category;
    }

    /// <summary>The stage it is at, for the scenario's stage.</summary>
    public string Stage => "tie-" + _stage;

    /// <summary>Why it failed, or null.</summary>
    public string? Failure { get; private set; }

    /// <summary>The ties read after the tie, once checked.</summary>
    public (uint One, uint Two)? Ties { get; private set; }

    /// <summary>One step: true while it runs; false once it is done (<see cref="Failure"/> null) or failed.</summary>
    /// <param name="session">The session.</param>
    /// <param name="now">The session clock.</param>
    public bool Step(IGameSessionView session, double now)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (double.IsNaN(_since))
        {
            _since = now;
        }

        var c = CultureInfo.InvariantCulture;
        if (_handle is { } handle)
        {
            if (handle.Outcome is not { } outcome)
            {
                return Within(now, "the server's answer to " + _stage);
            }

            _handle = null;
            switch (_stage)
            {
                case "grant" when outcome.Succeeded:
                    _log.Info(_category, $"tie: the server set the {BuffBotPortalWire.SideWord(_portal.Side)} portal to {_portal.Name} (weenie {_portal.Wcid}); reading the ties back");
                    _handle = session.Tools.ReadPortalTies(ActionSource.Host);
                    return Next(now, "read");
                case "read" when outcome.Succeeded && handle is ToolHandle<PortalResult> { Result: { } read }:
                    if (BotPortals.TieMismatch(_portal, read.TieOne, read.TieTwo) is { } why)
                    {
                        return Fail(why);
                    }

                    Ties = (read.TieOne, read.TieTwo);
                    _log.Info(_category, string.Create(c, $"tie: checked, ACE holds ties {read.TieOne} and {read.TieTwo}"));
                    return false;
                default:
                    return Fail(string.Create(c, $"{_stage}: {outcome.Kind} 0x{outcome.Code:X4}{(outcome.Detail is null ? string.Empty : " (" + outcome.Detail + ")")}"));
            }
        }

        if (_stage == "grant")
        {
            _handle = session.Tools.GrantPortalTie(_portal.Side == BuffBotPortalSide.Left, _portal.Wcid, ActionSource.Host);
            _log.Info(_category, string.Create(c, $"tie: the {BuffBotPortalWire.SideWord(_portal.Side)} portal to {_portal.Name}: asking the server to set it to portal weenie {_portal.Wcid}"));
            return true;
        }

        return Fail("TODO(m6-koji-portal-tie): no stage " + _stage);
    }

    private bool Next(double now, string stage)
    {
        _stage = stage;
        _since = now;
        return true;
    }

    private bool Within(double now, string what) =>
        now - _since <= SettleSeconds || Fail(string.Create(CultureInfo.InvariantCulture, $"{_stage}: still waiting after {SettleSeconds:0.#} s for {what}"));

    private bool Fail(string why)
    {
        Failure = $"the tie of the {BuffBotPortalWire.SideWord(_portal.Side)} portal to {_portal.Name}: {why}";
        _log.Error(_category, Failure);
        return false;
    }
}
