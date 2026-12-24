using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quartermaster;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// M6 16 E5e1, E5e2 (docs/automation-engine.md section 2.5; m6-plan.md D139, D41, D90): what the job states to the session's <see cref="Wardrobe"/>, once a session.
/// <para><b>Its ground</b> and SpellTable, for a rearm with no ground at hand (the recovery table, the recall home: <see cref="Wardrobe.RearmJudge"/>).</para>
/// <para><b>The cast chance its gear keeps read</b>: the chance its fight casts at (<see cref="FightCastChance"/>). The field's make-room rule, the town trip's sale and the sale's context read it there, so a caster is kept
/// or sold by one chance wherever it is asked.</para>
/// </summary>
public sealed partial class AutopilotScenario
{
    private GameState? _wardrobeState;

    /// <summary>
    /// The chance the job's fight casts at, with who says so; null when the job says nothing (the den job with no option: its fight casts at <see cref="Mage.BuffOptions.DefaultCastChance"/>, and the wardrobe reads
    /// her settings file's <c>plan_cast_chance</c> unstated). The same rule as the fight's own options (<see cref="Scenarios.Journey.JourneyStations.DenFightBuff"/>): the command line's <c>--buff-cast-chance</c> wins
    /// when given, whatever the job; else the level up job's fight is given her settings file's <c>plan_cast_chance</c>.
    /// </summary>
    /// <param name="options">The autopilot's options.</param>
    internal static (double Chance, string Source)? FightCastChance(AutopilotOptions options)
    {
        if (options.FightCastChanceGiven is { } given)
        {
            return (given, "the command line's --buff-cast-chance, the chance the fight casts at whatever the job");
        }

        return options.Job == AutopilotJob.LevelUp ? (options.GroundRules?.Settings.PlanCastChance ?? AutopilotSettings.DefaultPlanCastChance, "the level up job: her settings file's plan_cast_chance, the chance its fight casts at") : null;
    }

    /// <summary>States the job's ground and the chance its fight casts at to the session's wardrobe, once a session's read model. A reconnect keeps the model: <c>GameSession</c> makes one in its constructor.</summary>
    /// <param name="session">The session.</param>
    private void BindWardrobe(IGameSessionView session)
    {
        if (ReferenceEquals(_wardrobeState, session.State))
        {
            return;
        }

        _wardrobeState = session.State;
        ReserveGear.For(session.State).TravelLight = _options.TravelLight;
        var wardrobe = Wardrobe.For(session.State);
        wardrobe.StateGround(_ground, _context.Spells); // M6 16 E5e2: the job's ground, for a rearm with no ground at hand (the recovery table, the recall home)
        var outfitDesk = OutfitScoreDesk.For(session.State);
        outfitDesk.Arm(_options.OutfitScore, _log, () => _clock, _options.OutfitSearch, _options.GearKeep, _options.OutfitOutdoor, _options.OutfitArmour, _options.OutfitField, _options.GearSpares); // --outfit-score, --outfit-search, --gear-keep, --outfit-outdoor, --outfit-armour, --outfit-field and --gear-spares (docs/rating.md, sections 12 to 15; docs/session.md section 65)
        outfitDesk.NextGrounds = NextGroundsOf;
        outfitDesk.AroundGrounds = AroundGroundsOf;
        GearKeepMemory.For(session.State).Jobs = GearKeepJobs; // the gear keep's utility lines: the rolls of the ladder errands she will take
        foreach (var line in _options.GearJudgeLines())
        {
            _log.Info(LogCategory, line);
        }

        if (FightCastChance(_options) is not var (chance, source))
        {
            return;
        }

        wardrobe.StateKeepCastChance(chance, source);
        _log.Info(LogCategory, _options.FightCastChanceGiven is null
            ? string.Create(CultureInfo.InvariantCulture, $"ladder: the gear keeps' cast chance: {chance} (her settings file's plan_cast_chance: the field's make-room rule and the town trip's sale keep a caster by the chance the fight casts at)")
            : string.Create(CultureInfo.InvariantCulture, $"wardrobe: the gear keeps' cast chance: {chance} (--buff-cast-chance: the fight casts at the command line's chance{(_options.Job == AutopilotJob.LevelUp ? string.Create(CultureInfo.InvariantCulture, $", not her settings file's plan_cast_chance {(_options.GroundRules?.Settings.PlanCastChance ?? AutopilotSettings.DefaultPlanCastChance)}") : string.Empty)}, and the field's make-room rule and the town trip's sale keep a caster by it)"));
    }
}
