using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Mage;

/// <summary>
/// The death's rebuff of a role that swings: its whole pass, with nothing before it (docs/hazzard.md, "His own buffs"). The inner fight's buff stage asks the magic mode first, and ACE puts a player with no caster in hand
/// back in peace (Player_Combat.cs 872-882 @95ef426d); the pass takes the caster in hand itself.
/// </summary>
internal sealed class OwnPassLeg(IReadOnlyDictionary<uint, SpellInfo> spells, BuffOptions options, ILogSink log) : IFightLeg
{
    private BuffCycle? _pass;

    public string Name => "own-pass";

    /// <summary>The names the inner fight gives them: <c>buffs</c> while the pass goes, <c>place</c> once it ended.</summary>
    public string Stage { get; private set; } = "buffs";

    public string? Failure { get; private set; }

    public double? WhereMaxMetres => null;

    public long Unmatched => 0;

    public int Kills => 0;

    public string BuffsNote { get; private set; } = "n/a";

    public bool BuffsAllUp => BuffsNote == "skipped" || _pass?.Result is { Wanted: > 0 } result && result.Active >= result.Wanted;

    public IReadOnlyList<string> BuffMisses => _pass?.Result?.Misses ?? _down;

    private readonly List<string> _casts = [];
    private readonly List<BuffCycle.LineState> _lines = [];
    private IReadOnlyList<string> _down = [];

    public string VerdictFields() => "buffs=" + BuffsNote;

    public ScenarioStatus Step(IGameSessionView session, double now)
    {
        if (_pass is null)
        {
            _pass = BuffPasses.Pass(session, spells, options, log);
            if (_pass.PassCastsNow(now, _casts, FightScenario.TopUpSeconds) == 0)
            {
                _pass.ReadLines(now, _lines);
                _down = [.. _lines.Where(l => !l.Active).Select(l => l.Line.Name).Union(_pass.DueNames).Select(name => name + ":not-now")]; // not to be cast now: no wand, or mana that does not pay for them
                (BuffsNote, Stage) = (_down.Count == 0 ? "skipped" : "not-now", "place");
                return ScenarioStatus.Running;
            }

            if (!_pass.Start(now))
            {
                return Fail();
            }
        }

        switch (_pass.Step(now))
        {
            case BuffStatus.Running:
                return ScenarioStatus.Running;
            case BuffStatus.Failed:
                return Fail();
            default:
                BuffsNote = string.Create(CultureInfo.InvariantCulture, $"topped-up:{_pass.Result?.Cast ?? 0}");
                Stage = "place";
                return ScenarioStatus.Running;
        }
    }

    public void Dispose()
    {
    }

    private ScenarioStatus Fail()
    {
        Failure = "buffs: " + (_pass?.Result is { } result ? result.SwapFailure ?? result.Failure : "a pass is already running");
        return ScenarioStatus.Failed;
    }
}
