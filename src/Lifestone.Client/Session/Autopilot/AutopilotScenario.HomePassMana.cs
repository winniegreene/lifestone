using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// m6-home-pass-mana (the owner's ruling of 2026-11-22; docs/session.md section 144's open item, section 196): the home station needs 60% mana before its buff pass (<see cref="BuffSpec"/>'s
/// <see cref="JourneyStations.MageBuffManaPercent"/>), and since one pass a trip (section 144) that pass often casts nothing. Sprint run 11 (<c>cache/m6/sprint/run11/step3-levelup.log</c>, 2026-11-21) at 16:39:55.695 UTC read mana 209 of
/// 382 after the gate recast's pass (<c>vitals: needs ... mana 60%</c>), and pressed Meditative Trance for 4.2 s (16:39:55.701 to 16:39:59.857) before a pass that cast nothing. The rule, check, act, check:
/// <list type="bullet">
/// <item><b>Check before</b>, as the home station begins: the lines a pass begun now would cast (<see cref="BuffCycle.PassCastsNow(double, List{string}, double)"/>: the pass's own choice, with the home station's start margin, the
/// command line's <c>--buff-start-margin-s</c> or <see cref="BuffOptions.OneBuffCycleSeconds"/> as <c>JourneyStations</c> sets it, and section 144's start rule for a line standing by her own spell), so a line due or about to be due within
/// that margin is one to cast. A count in doubt (a school's skill unread, the armour memory not seeded) keeps the need.</item>
/// <item><b>Act</b>: with none to cast, the station asks no mana before its pass (its health and stamina needs stand); with any, the need stands as before.</item>
/// <item><b>Check after</b>, at the station's end: the pass's verdict and her mana, and the lines a pass begun then would cast; one not ok is a warning.</item>
/// </list>
/// Only the home station's pass (<see cref="BuffSpec"/>): the passes in the ground keep their need. Lifestone's own rule; no game number in it.
/// </summary>
public sealed partial class AutopilotScenario
{
    /// <summary>The log lines' prefix.</summary>
    internal const string HomePassManaPrefix = "buff: home pass mana: ";

    /// <summary>Lifestone's own switch for <see cref="HomePassManaNeed"/>, so a test can show the fault it closes (true: the rule runs; false: the need always stands, as before it).</summary>
    internal bool HomePassManaSkips { get; set; } = true;

    private readonly List<string> _homePassCasts = [];
    private bool _homeManaSkipped;

    /// <summary>The home station's needs after the rule (see the class): <paramref name="needs"/> as they stand, or with no mana need when the pass would cast nothing. No pass of a role that casts nothing in the field asks mana.</summary>
    private StationNeeds HomePassManaNeed(AutopilotState state, StationSpec spec, StationNeeds needs)
    {
        _homeManaSkipped = false;
        if (spec.Kind == StationKinds.Buff && _session is { State.Policy.Role.CastsInTheField: false })
        {
            return needs with { MinManaPercent = 0 }; // its pass casts what the mana at hand pays for
        }

        if (!HomePassManaSkips || state != AutopilotState.Buff || !ReferenceEquals(spec, BuffSpec) || needs.MinManaPercent <= 0 || _session is not { } session)
        {
            return needs;
        }

        var c = CultureInfo.InvariantCulture;
        _buffOptions ??= _options.Buff ?? new BuffOptions();
        var margin = _buffOptions.StartPassMarginSeconds; // the home station's start pass margin, as JourneyStations sets it for StartPassArgument
        var casts = BuffReads(session).PassCastsNow(_clock, _homePassCasts, margin);
        var mana = ManaWords(session);
        var read = casts < 0
            ? "the lines a pass begun now would cast cannot be read (a school's skill unread, or the armour memory not seeded)"
            : string.Create(c, $"a pass begun now would cast {casts} line(s){(casts > 0 ? " (" + string.Join(", ", _homePassCasts) + ")" : string.Empty)}, by its own choice and its start margin {margin:0} s");
        _log.Info(LogCategory, string.Create(c, $"{HomePassManaPrefix}check before (m6-home-pass-mana): {read}; {mana}, the station's need {needs.MinManaPercent:0}% mana"));
        if (casts != 0)
        {
            _log.Info(LogCategory, string.Create(c, $"{HomePassManaPrefix}act: the need stands: {needs.MinManaPercent:0}% mana before the pass, as before ({(casts < 0 ? "a count in doubt is never nothing due" : "a line is due or about to be due")})"));
            return needs;
        }

        _homeManaSkipped = true;
        var after = needs with { MinManaPercent = 0 };
        _log.Info(LogCategory, string.Create(c, $"{HomePassManaPrefix}act: no line is due or about to be due: the station asks no mana before its pass, so no top-up before it (its {needs.MinManaPercent:0}% need is for a pass that casts; the owner's ruling of 2026-11-22); check after: its needs read health {after.MinHealthPercent:0}%, stamina {after.MinStaminaPercent:0}%, mana {after.MinManaPercent:0}%"));
        return after;
    }

    /// <summary>The check after of a home pass begun with no mana need (see the class): its verdict, her mana, and what a pass begun now would cast; a pass not ok is a warning.</summary>
    private void HomePassManaCheckAfter(IGameSessionView session, string station, bool ok, string fields)
    {
        if (!_homeManaSkipped)
        {
            return;
        }

        _homeManaSkipped = false;
        var c = CultureInfo.InvariantCulture;
        _buffOptions ??= _options.Buff ?? new BuffOptions();
        var casts = BuffReads(session).PassCastsNow(_clock, _homePassCasts, _buffOptions.StartPassMarginSeconds);
        var line = string.Create(c, $"{HomePassManaPrefix}check after (m6-home-pass-mana): the {station} station begun with no mana need ended ok={(ok ? "yes" : "no")}; {ManaWords(session)}; a pass begun now would cast {(casts < 0 ? "a count in doubt" : casts.ToString(c) + " line(s)")} ({fields})");
        if (ok)
        {
            _log.Info(LogCategory, line);
        }
        else
        {
            _log.Warn(LogCategory, line);
        }
    }

    private static string ManaWords(IGameSessionView session) =>
        session.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxMana, out var cur, out var max) && max > 0
            ? string.Create(CultureInfo.InvariantCulture, $"mana {cur} of {max} ({100.0 * cur / max:0}%)")
            : "mana unread";
}
