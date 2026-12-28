using System.Globalization;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// The stops after the trap plates a step's walk crosses (docs/session.md section 218, "Trap plates"; <see cref="QuestTrapStops"/>). Check: her health, mana and enchantments are read when the walk begins and on every frame of it;
/// a plate's effect stops the walk where she stands. Act: the stop the step names: Heal Self to full (the owner, 2026-11-24: she heals to full before she walks on), a wait for her mana, or her own buff pass. Check: read again; the
/// same walk then goes on. A step's last stop, due when the walk has ended, is taken before the next step.
/// </summary>
public sealed partial class QuestRun
{
    /// <summary>The Heal Self casts one heal stop makes before it stops by name (Lifestone's own bound: her top heal lands 30 to 50 a cast and the route prices at most three 35 to 70 bolts).</summary>
    public const int MaxTrapHeals = 6;

    /// <summary>The mana stop's bound: this many times the seconds the route prices for it (Lifestone's own margin), or <see cref="QuestStepLeg.RestSeconds"/> when it prices none.</summary>
    public const double TrapWaitFactor = 3;

    /// <summary>The bound on the buff pass after a dispel plate, in seconds (Lifestone's own: 41 lines at her cast time with its fizzles).</summary>
    public const double TrapRebuffSeconds = 600;

    private readonly Dictionary<QuestTrapStop, int> _trapTaken = [];
    private QuestStep? _trapStep;
    private QuestTrapRead _trapBefore;

    /// <summary>Her read now (0 where a vital is not read).</summary>
    private QuestTrapRead TrapRead()
    {
        var q = S.State.Self.Qualities;
        q.TryGetVitalLevels(MageTemplate.MaxHealth, out var health, out var healthMax);
        q.TryGetVitalLevels(MageTemplate.MaxMana, out var mana, out var manaMax);
        return new QuestTrapRead(health, healthMax, mana, manaMax, q.ActiveEnchantments.Length);
    }

    /// <summary>A step begins: its plates are watched from her read now.</summary>
    private void BeginTraps(QuestStep step)
    {
        _trapTaken.Clear();
        _trapStep = step.Traps is { Count: > 0 } ? step : null;
        if (_trapStep is not null)
        {
            _trapBefore = TrapRead();
            Log(string.Create(CultureInfo.InvariantCulture, $"trap: check before: step {step.Index}'s walk crosses {string.Join(", ", step.Traps!.Select(t => $"{t.Name} 0x{t.Plate:X8} ({t.Stop.ToString().ToLowerInvariant()})"))}; {_trapBefore}"));
        }
    }

    /// <summary>A step's walk has ended: a stop still due is taken before the next step, then each named stop is logged with how often it was taken.</summary>
    private IEnumerable<ActionHandle?> EndTraps(QuestStep step)
    {
        if (_trapStep is null || Failure is not null)
        {
            yield break;
        }

        if (QuestTrapStops.Due(step.Traps!, _trapTaken, _trapBefore, TrapRead(), out var why) is { } due)
        {
            foreach (var h in TrapStop(due, why, step.What)) { yield return h; }
        }

        foreach (var stop in step.Traps!.Select(t => t.Stop).Distinct())
        {
            Log(string.Create(CultureInfo.InvariantCulture, $"trap: step {step.Index}: {stop.ToString().ToLowerInvariant()} named {step.Traps!.Count(t => t.Stop == stop)}, taken {_trapTaken.GetValueOrDefault(stop)}"));
        }

        _trapStep = null;
    }

    /// <inheritdoc />
    protected override string? OwnWalkStop() =>
        _trapStep is { Traps: { } traps } && QuestTrapStops.Due(traps, _trapTaken, _trapBefore, TrapRead(), out var why) is not null ? "trap-stop: " + why : null;

    /// <inheritdoc />
    protected override IEnumerable<ActionHandle?> TakeOwnWalkStop(string why, string what)
    {
        if (_trapStep is not { Traps: { } traps } || QuestTrapStops.Due(traps, _trapTaken, _trapBefore, TrapRead(), out var reading) is not { } due)
        {
            yield break;
        }

        foreach (var h in TrapStop(due, reading, what)) { yield return h; }
    }

    /// <summary>One stop, check, act, check; a stop that cannot be made safe stops the run by name.</summary>
    private IEnumerable<ActionHandle?> TrapStop(QuestTrapStop stop, string why, string what)
    {
        _trapTaken[stop] = _trapTaken.GetValueOrDefault(stop) + 1;
        Recoveries++;
        var before = TrapRead();
        Log($"trap: stop: the walk to {what} stops where she stands: {why}");
        Say(AutopilotPlain.TrapStop(stop.ToString().ToLowerInvariant(), what));
        switch (stop)
        {
            case QuestTrapStop.Heal:
                foreach (var h in HealForQuestLeg("trap")) { yield return h; }

                break;
            case QuestTrapStop.Mana:
                foreach (var h in TrapMana()) { yield return h; }

                break;
            default:
                foreach (var h in TrapRebuff(before)) { yield return h; }

                break;
        }

        _trapBefore = TrapRead();
        Log($"trap: check after: {before} -> {_trapBefore}; the walk goes on");
    }

    /// <summary>Heal Self to full (<see cref="HealTopOff"/>): each cast checked by her health rising; a heal the mana cannot pay waits for the mana first; not full after <see cref="MaxTrapHeals"/> casts stops by name.</summary>
    private IEnumerable<ActionHandle?> HealForQuestLeg(string stage, int targetPercent = 100)
    {
        var c = CultureInfo.InvariantCulture;
        for (var cast = 0; ; cast++)
        {
            var levels = HealTopOff.Levels(S.State, Context.Spells, out var levelsWhy);
            var q = S.State.Self.Qualities;
            q.TryGetVitalLevels(MageTemplate.MaxHealth, out var health, out var healthMax);
            if (targetPercent < 100 && (health * 100 >= healthMax * targetPercent || LiveAttacker() != 0))
                yield break;
            q.TryGetVitalLevels(MageTemplate.MaxMana, out var mana, out _);
            var next = HealTopOff.Next(health, healthMax, mana, levels);
            Log($"{stage}: heal: {next.Why}{(levels.Length == 0 ? " (" + levelsWhy + ")" : string.Empty)}");
            if (next.Move == HealMove.Full)
            {
                yield break;
            }

            if (cast >= MaxTrapHeals)
            {
                Stop($"{stage}-stop:heal-short", string.Create(c, $"health {health} of {healthMax} after {MaxTrapHeals} Heal Self casts: she does not walk on hurt"));
                yield break;
            }

            if (next.Move == HealMove.ManaFirst)
            {
                foreach (var h in TrapMana()) { yield return h; }

                continue;
            }

            var spell = VitalsMeans.HealSelf[levels[next.Level].Index];
            foreach (var h in WarBoltPick.MagicBeforeCast(S, 5, Log)) { yield return h; }

            var sent = S.Actions.Cast(spell, S.State.Self.Guid, ActionSource.Automation);
            yield return sent;
            foreach (var h in Until(() => S.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxHealth, out var now, out _) && now > health, AfterSeconds)) { yield return h; }

            S.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxHealth, out var after, out _);
            Log(string.Create(c, $"{stage}: heal: {levels[next.Level].Name}: {Describe(sent)}; health {health} -> {after}"));
        }
    }

    /// <summary>Stands still until her mana is full, an attack, or the bound (<see cref="TrapWaitFactor"/> times the route's price); short at the bound, she goes on, warned by name (docs/autopilot-rules.md: a bar none of her means fills is gone on from).</summary>
    private IEnumerable<ActionHandle?> TrapMana()
    {
        var priced = _trapStep?.Traps?.FirstOrDefault(t => t.Stop == QuestTrapStop.Mana)?.Seconds ?? 0;
        var bound = priced > 0 ? priced * TrapWaitFactor : RestSeconds;
        var started = S.Clock.Now;
        bool Full() => S.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxMana, out var m, out var max) && m >= max;
        foreach (var h in Until(() => Full() || LiveAttacker() != 0, bound)) { yield return h; }

        var waited = S.Clock.Now - started;
        if (!Full())
        {
            Warn(Stage, string.Create(CultureInfo.InvariantCulture, $"trap-stop:mana-short: mana {Mana()} after {waited:0.0} s of the {bound:0} s bound ({(LiveAttacker() != 0 ? "a creature attacks her" : "the bound passed")}; the route prices {priced:0} s): she goes on"));
            yield break;
        }

        Log(string.Create(CultureInfo.InvariantCulture, $"trap: mana: back to {Mana()} in {waited:0.0} s (the route prices {priced:0} s)"));
    }

    /// <summary>Her own buff pass where she stands (docs/autopilot-rules.md, "Her own buffs, not the bot's"), bounded by <see cref="TrapRebuffSeconds"/>; no cycle in the run, or a pass that fails, stops by name.</summary>
    private IEnumerable<ActionHandle?> TrapRebuff(QuestTrapRead before)
    {
        if (Context.Facts.OwnBuffs is not { } own)
        {
            Stop("trap-stop:no-buff-cycle", $"a dispel plate took her buffs ({before}) and this run has no buff cycle of her own to cast them again");
            yield break;
        }

        var cycle = own(S);
        if (!cycle.StartRebuff(S.Clock.Now, forced: false))
        {
            Stop("trap-stop:rebuff-busy", "her buff cycle is already in a pass: the rebuff after the dispel plate is not started");
            yield break;
        }

        var started = S.Clock.Now;
        var status = BuffStatus.Running;
        while (status == BuffStatus.Running && S.Clock.Now - started < TrapRebuffSeconds)
        {
            status = cycle.Step(S.Clock.Now);
            yield return null;
        }

        var after = TrapRead();
        Log(string.Create(CultureInfo.InvariantCulture, $"trap: rebuff: the pass ended {status} in {S.Clock.Now - started:0.0} s: {cycle.Result?.Active ?? 0} of {cycle.Result?.Wanted ?? 0} lines stand; {before.Buffs} -> {after.Buffs} enchantments"));
        if (status != BuffStatus.Done)
        {
            Stop("trap-stop:rebuff-failed", string.Create(CultureInfo.InvariantCulture, $"her buff pass after the dispel plate ended {status} ({(status == BuffStatus.Running ? $"not done in {TrapRebuffSeconds:0} s" : cycle.Result?.Failure ?? "no reason")})"));
        }
    }
}
