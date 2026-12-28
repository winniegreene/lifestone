using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>
/// M6 rest dance (<c>m6-rest-dance</c>, docs/session.md section 211; run 15, <c>cache/m6/sprint/run15/step3-levelup.log</c> 12:59:24 to 13:00:24 UTC: Qwinnie at level 73 lay down between pulls on the Armored Tusker ground though her spells
/// refill her far faster): at the rest point before a pull, with no attacker, after Heal Self and before the rest, the mana short of the need is restored by spells when they beat the rest in seconds (<see cref="PullRestSpells"/>, pure, every
/// number read from her book and vitals now). When a heal is due, the need is its price alone. Otherwise the need is the rest's own mana target. The press is the
/// fight's own (<see cref="StartDance"/>, its busy and fizzle rules), Revitalize Self the refill's (<see cref="StartRevitalize"/>); each logs one line before with the seconds of every means, and one line after with what it moved. With no spell
/// that beats it, one line says why, once, and the rest stands (a wait on her feet in peace).
/// </summary>
public sealed partial class FightScenario
{
    /// <summary>A stretch of the wait that measures the standing stamina rate lasts at least this long, in seconds: one of ACE's vital heartbeats (<c>Creature_Vitals.cs</c> @95ef426d: a vital gains its rate each 5 s).</summary>
    private const double RestRateMeasureSeconds = 5;

    private uint _pullHealPrice; // Cost of an unaffordable heal, or zero when no heal is pending.
    private string? _pullHealShortWhy; // PullHealBegins' line for that, said by the rest point with what follows it
    private string? _pullSpellsNoted; // the last reason no spell was cast, said once a run
    private PullRestSpellMove _pullSpellAct; // the act in flight, for its check after
    private uint _pullSpellMana;
    private uint _pullSpellStamina;
    private double _pullSpellExpect;
    private double _pullPressSeconds = double.NaN; // a first-try press that landed, measured in this fight
    private double _pullRefillSeconds = double.NaN; // a first-try Revitalize Self that landed, measured in this fight
    private double _pullRestStaminaRate = double.NaN; // the stamina a second of a stretch of the standing wait, measured

    /// <summary>The presses the rest point made in place of a rest (M6 rest dance, report-only).</summary>
    public int PullSpellPresses { get; private set; }

    /// <summary>The Revitalize Self casts the rest point made in place of a rest (M6 rest dance, report-only).</summary>
    public int PullSpellRevitalizes { get; private set; }

    /// <summary>
    /// The check before at the rest point (see the type): true when a press or a Revitalize Self began. The facts are read now; the decision is <see cref="PullRestSpells.Decide"/>'s; its line names every number and the seconds of each means.
    /// </summary>
    private bool PullSpellsBegin(IGameSessionView session, double clock, in CellFrame here, GroundPullRest rule, in PullRestPlan plan, uint mana, uint manaMax, uint stamina, uint staminaMax)
    {
        var planNeed = plan.Wanted ? plan.ManaTargetNow(manaMax) : 0u;
        var need = _pullHealPrice > 0 ? _pullHealPrice : planNeed;
        if (need <= mana || !_options.Mana.On || manaMax == 0 || staminaMax == 0)
        {
            _pullSpellsNoted = null;
            SayHealShort(acting: false);
            return false;
        }

        var q = session.State.Self.Qualities;
        var presses = clock < _danceAsideUntil ? default : _danceLevels.AsSpan(0, _danceCount);
        var now = PressAt(presses, stamina, mana, manaMax, out var pressIndex);
        var shareStamina = Math.Max(stamina, (uint)Math.Ceiling(PullRestRule.PressStaminaShare * staminaMax));
        var atShare = PressAt(presses, shareStamina, mana, manaMax, out _);
        var refill = now.Net > 0 ? RefillAt(clock, mana + (uint)Math.Floor(now.Net), stamina > now.Taken ? stamina - now.Taken : 0, staminaMax, out _) : RefillAt(clock, mana, stamina, staminaMax, out _);
        var refillNow = RefillAt(clock, mana, stamina, staminaMax, out var refillIndex);
        var floor = rule.FullPercent > 0 ? rule.FullPercent : rule.StaminaPercent;
        var restRate = RestStaminaRate(q, out var restSource);
        var facts = new PullRestSpellInput
        {
            Mana = mana,
            ManaMax = manaMax,
            Stamina = stamina,
            StaminaMax = staminaMax,
            ManaNeed = need,
            StaminaFloor = floor <= 0 ? 0 : (uint)Math.Ceiling(staminaMax * floor / 100.0),
            StaminaTarget = plan.Wanted ? plan.StaminaTarget : 0,
            Now = now,
            AtShare = atShare,
            Refill = refill,
            RefillNow = refillNow,
            RestStaminaPerSecond = restRate,
            RestManaPerSecond = _pullRestManaRate,
            PressShare = PullRestRule.PressStaminaShare,
        };
        var d = PullRestSpells.Decide(in facts);
        if (d.Why == PullRestSpells.SinglePress && PullRestHostileOwn(session, in here, rule, out _, out _, out _))
        {
            SayHealShort(acting: false);
            return false;
        }

        if (d.Move == PullRestSpellMove.None)
        {
            SayHealShort(acting: false);
            if (!string.Equals(_pullSpellsNoted, d.Why, StringComparison.Ordinal))
            {
                _pullSpellsNoted = d.Why;
                var text = "rest: by spells: none: " + d.Why + "; " + Line() + " (m6-rest-dance)";
                if (d.Why == PullRestSpells.SecondsUnknown)
                {
                    _log.Warn(LogCategory, text); // the loud TODO: a fact not read
                }
                else
                {
                    _log.Info(LogCategory, text);
                }
            }

            return false;
        }

        _pullSpellsNoted = null;
        SayHealShort(acting: true);
        (_pullSpellAct, _pullSpellMana, _pullSpellStamina) = (d.Move, mana, stamina);
        if (d.Move == PullRestSpellMove.Press)
        {
            _pullSpellExpect = now.Net;
            PullSpellPresses++;
            _log.Info(LogCategory, "rest: by spells: check before: the press: " + d.Why + "; " + Line() + "; no rest (m6-rest-dance)");
            _preempting = true; // back to the choice after it: the rest point decides again (the heal, the pull)
            _phase = Phase.Mana;
            StartDance(session, pressIndex, mana, manaMax, stamina, staminaMax, clock);
            return true;
        }

        _pullSpellExpect = refillNow.Mean;
        PullSpellRevitalizes++;
        _log.Info(LogCategory, "rest: by spells: check before: Revitalize Self: " + d.Why + "; " + Line() + "; no rest (m6-rest-dance)");
        _phase = Phase.Mana;
        StartRevitalize(session, refillIndex, mana, manaMax, stamina, staminaMax, clock, "the rest point's round (m6-rest-dance)");
        return true;

        // The decision's numbers, built only when a line is written (the rest point is asked at every choice with no attacker).
        string Line() => string.Create(
            CultureInfo.InvariantCulture,
            $"mana {mana} of {manaMax}, the need {need} ({(_pullHealPrice > 0 ? _drain.HealName : "the rest's target")}), stamina {stamina} of {staminaMax}{(facts.StaminaFloor > 0 ? $" (the ground's line {facts.StaminaFloor})" : string.Empty)}; " +
            $"the press now {(now.Net > 0 ? $"nets {now.Net:0.#} for {now.Taken} stamina in {now.Seconds:0.##} s" : "nets nothing")}, at the share {atShare.Net:0.#} for {atShare.Taken}; " +
            $"Revitalize Self after the press {Refill(refill)}, now {Refill(refillNow)}; " +
            $"the rest {restRate:0.##} stamina a second ({restSource}), {_pullRestManaRate:0.##} mana a second (the rest's measure, else its seed); " +
            $"seconds: by spells {SecondsWord(d.SpellSeconds)}, by the rest {SecondsWord(d.RestSeconds)} ({d.WaitFor} stamina waited for, then the press), by the regeneration alone {SecondsWord(d.RegenSeconds)}");

        static string Refill(in RefillMeans m) => m.Mean > 0
            ? string.Create(CultureInfo.InvariantCulture, $"{m.Mean:0.#} stamina (top {m.Top}) for {m.Cost:0.#} mana in {m.Seconds:0.##} s ({m.Mean / m.Seconds:0.#} a second)")
            : "none payable";
    }

    /// <summary>The check after a press or a Revitalize Self the rest point made: one line with what it moved against what it was read to give. False when no such act was in flight.</summary>
    private bool PullSpellAfter(IGameSessionView session, bool landed, string? why = null)
    {
        if (_pullSpellAct == PullRestSpellMove.None)
        {
            return false;
        }

        var act = _pullSpellAct;
        _pullSpellAct = PullRestSpellMove.None;
        var q = session.State.Self.Qualities;
        q.TryGetVitalLevels(MageTemplate.MaxMana, out var mana, out var manaMax);
        q.TryGetVitalLevels(MageTemplate.MaxStamina, out var stamina, out var staminaMax);
        _log.Info(
            LogCategory,
            string.Create(
                CultureInfo.InvariantCulture,
                $"rest: by spells: check after: {(act == PullRestSpellMove.Press ? "the press" : "Revitalize Self")} {(landed ? "landed" : "did not land")}{(why is null ? string.Empty : " (" + why + ")")}: read to give {_pullSpellExpect:0.#} {(act == PullRestSpellMove.Press ? "mana" : "stamina")}; mana {_pullSpellMana} -> {mana} of {manaMax} ({(int)mana - (int)_pullSpellMana:+0;-0;0}), stamina {_pullSpellStamina} -> {stamina} of {staminaMax} ({(int)stamina - (int)_pullSpellStamina:+0;-0;0}); the rest point decides again (m6-rest-dance)"));
        return true;
    }

    /// <summary>A cast the rest point reads its seconds from landed on its first try: its seconds are the fight's own measure from now on.</summary>
    private void NoteRestDanceSeconds(bool press, in CastReport report)
    {
        if (report.End.Succeeded() && report.Tries == 1 && report.Seconds > 0)
        {
            if (press)
            {
                _pullPressSeconds = report.Seconds;
            }
            else
            {
                _pullRefillSeconds = report.Seconds;
            }
        }
    }

    /// <summary>A stretch of the wait ended: long enough and short of the maximum, it measures the standing stamina a second.</summary>
    private void NoteRestStaminaRate(double seconds, uint from, uint stamina, uint staminaMax)
    {
        if (seconds >= RestRateMeasureSeconds && stamina > from && stamina < staminaMax)
        {
            _pullRestStaminaRate = (stamina - from) / seconds;
        }
    }

    /// <summary>PullHealBegins' line for a heal the mana did not pay, said once with what follows it: a spell first, or the rest as before.</summary>
    private void SayHealShort(bool acting)
    {
        if (_pullHealShortWhy is not { } why)
        {
            return;
        }

        _pullHealShortWhy = null;
        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"rest: no {_drain.HealName} before it: {why}: {(acting ? "the mana first by spells, then the heal (m6-rest-dance)" : "the rest as before")} (m6-pull-heal)"));
    }

    /// <summary>The press that nets the most from <paramref name="stamina"/> at the mana held (<see cref="ManaOrder.BestNetLevel"/>, the rest's own pick), its give cut at the missing mana (<see cref="BuffStatMods.Transfer"/>), its seconds.</summary>
    private PressMeans PressAt(ReadOnlySpan<DanceLevel> presses, uint stamina, uint mana, uint manaMax, out int index)
    {
        index = presses.IsEmpty ? -1 : ManaOrder.BestNetLevel(presses, stamina, mana, _manaConversion, _options.Mana.TryChance, out _);
        if (index < 0)
        {
            return default;
        }

        var level = presses[index];
        var row = level.Row;
        BuffStatMods.Transfer(in row, stamina, manaMax > mana ? manaMax - mana : 0, out var taken, out var given);
        var net = given - Math.Min(ManaConversionModel.ExpectedCost(level.BaseMana, level.Power, _manaConversion), mana);
        var seconds = !double.IsNaN(_pullPressSeconds) ? _pullPressSeconds : SelfCastSeconds(_danceIndex[index] + 1);
        return new PressMeans(net, taken, seconds);
    }

    /// <summary>
    /// Between fights, Revitalize Self needs to leave enough for a conversion to mana.
    /// Its whole roll still has to fit the missing stamina above D88's floor.
    /// </summary>
    private RefillMeans RefillAt(double clock, uint mana, uint stamina, uint staminaMax, out int index)
    {
        index = -1;
        if (_refill.PercentAt(clock) <= 0 || _danceCount == 0 || clock < _danceAsideUntil)
        {
            return default;
        }

        var levels = _refill.Levels;
        var first = _danceLevels[0]; // lowest known and usable Stamina to Mana
        var forConversion = ManaOrder.FloorOf(first.BaseMana, first.Power, first.BaseMana, _manaConversion, _options.Mana);
        var at = VitalsPolicy.DanceRevitalize(levels, new RevitalizeAsk(mana, forConversion, stamina, staminaMax, _staminaFloor), out _);
        if (at < 0)
        {
            return default;
        }

        if (BuffStatMods.BoostOf(levels[at].SpellId) is not { } row)
        {
            _log.Warn(LogCategory, string.Create(CultureInfo.InvariantCulture, $"rest: by spells: TODO(m6-rest-dance-boost): Revitalize Self {levels[at].SpellId} has no boost row (BuffStatMods.Revitalize): it is not priced (m6-rest-dance)"));
            return default;
        }

        index = at;
        var mean = Math.Min(staminaMax, (row.Boost + row.Max) / 2.0);
        var cost = ManaConversionModel.ExpectedCost(levels[at].BaseMana, levels[at].Power, _manaConversion);
        var seconds = !double.IsNaN(_pullRefillSeconds) ? _pullRefillSeconds : SelfCastSeconds(RestDanceLevelOf(VitalsMeans.RevitalizeSelf, levels[at].SpellId));
        return new RefillMeans(mean, (uint)row.Max, cost, seconds);
    }

    /// <summary>The stamina a second of the standing wait: the rest's own measure, else ACE's regeneration on her (<see cref="VitalsPolicy.Regen"/>: StaminaRate 3 a 5 s heartbeat, the stance factor 1 standing in peace, her enchantments).</summary>
    private double RestStaminaRate(PlayerQualities q, out string source)
    {
        if (!double.IsNaN(_pullRestStaminaRate))
        {
            source = "measured standing at rest";
            return _pullRestStaminaRate;
        }

        source = "ACE's regeneration on her, not measured yet";
        return VitalsPolicy.Regen(VitalsPolicy.StaminaAtOne, 1.0, VitalsPolicy.RegenMultipliers(q).Stamina);
    }

    /// <summary>A self cast's seconds at <paramref name="level"/>: the ladder's <c>cast_seconds_self</c> (the live logs' means from the send to the proof, its <c>sources.vitals_policy</c>); NaN when the ladder holds no table.</summary>
    private static double SelfCastSeconds(int level)
    {
        var policy = LadderLoader.WarMage.VitalsPolicy;
        return policy.CastSecondsSelf.Count > 0 ? policy.SelfSeconds(level) : double.NaN;
    }

    /// <summary>The level (1 is I) of <paramref name="id"/> in <paramref name="ids"/>, or 1.</summary>
    private static int RestDanceLevelOf(IReadOnlyList<uint> ids, uint id)
    {
        for (var i = 0; i < ids.Count; i++)
        {
            if (ids[i] == id)
            {
                return i + 1;
            }
        }

        return 1;
    }

    private static string SecondsWord(double seconds) => double.IsNaN(seconds) ? "none" : double.IsInfinity(seconds) ? "never" : seconds.ToString("0.#", CultureInfo.InvariantCulture) + " s";
}
