using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>One fresh target, with the same attack pricing and spell levels as a planned fight.</summary>
internal readonly record struct ForecastAttack(Func<uint, SpellInfo?> Spell, Func<uint, bool> Knows,
    DebuffRows Rows, double Chance, int Cap) : CombatAttack.IBook
{
    private static readonly WarSpellPicker Model = new(new WarPickSettings());

    internal uint LifeInitPlusRanks { get; init; }
    internal Func<SpellInfo, string?>? ShortOf { get; init; }
    internal double BoltCycle { get; init; } = double.NaN;
    internal double OpenerCycle { get; init; } = double.NaN;

    // Forecasts start at full bars. The live host also accounts for its remaining transfer reserve.
    public SpellInfo? Available(uint id, uint mana) =>
        Knows(id) && Spell(id) is { } spell && mana >= GearCasts.ManaCeiling(spell, 0)
        && ShortOf?.Invoke(spell) is null ? spell : null;

    internal FightPicker Price(ref FightSnapshot s, uint wcid, WarOption bolt, string element,
        CasterWar? caster, double damageRating, IReadOnlyList<WarOption> options, bool creatureTrained)
    {
        var picker = new FightPicker(NullLogSink.Instance, "forecast") { Rows = Rows };
        FightPicker.FillTargetStats(ref s, wcid, null);
        s.DebuffLevel = Math.Clamp(Cap, 1, FightScenario.Levels);
        s.AllowedDebuffs = FightScenario.CastableDebuffs;
        FightScenario.FillDebuffBook(ref s, Rows, Knows, creatureTrained);
        s.BoltElement = element;
        var rating = caster is null || element == BoltElement.Unknown ? damageRating : WarBoltPick.BoltFactor(caster, wcid, element);
        var levels = CombatAttack.VulnerabilityLevels(in s, picker, in this, LifeInitPlusRanks, Chance);
        var measured = double.IsFinite(BoltCycle) && BoltCycle > 0;
        var cast = measured ? BoltCycle : bolt.EffectSeconds + Model.Settings.CastOverheadSeconds;
        s.DebuffCastSeconds = FightScenario.DebuffCastOnBoltFooting(OpenerCycle, measured, Model.Settings);
        Span<WarTarget> targets = stackalloc WarTarget[1];
        CombatAttack.Price(ref s, picker, bolt, Model, options, targets, 0, cast, rating, levels);
        return picker;
    }
}
