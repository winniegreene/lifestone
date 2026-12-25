using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// Steps 1 to 3 of the town visit, made before the visit's first walk by every visit (docs/autopilot-rules.md, "The town visit's order"; docs/session.md section 149): the rebind when her bind is wrong, the turn-ins that wait at
/// home, then the experience spend. Each step reads the state, acts, reads the state again, and one that has nothing to do says so once by name. The trip's station runs it at home and marks <see cref="TripPlan.PrefaceDone"/>,
/// so the resupply it starts does not run it again; a visit that is no trip (the town stop's sale, the death's kit and replace) runs it in its own script.
/// </summary>
internal sealed class VisitPreface(IGameSessionView session, JourneyContext context, Action<string> log, Action<string> fail, string prefix)
{
    private bool _xpUnpriced;

    /// <summary>The experience the spend put into raises.</summary>
    public long SpentXp { get; private set; }

    /// <summary>The raises the spend made.</summary>
    public int Raises { get; private set; }

    /// <summary>Why the spend ended as it did, or <c>none</c> before one.</summary>
    public string SpendWhy { get; private set; } = "none";

    /// <summary>The one start of the bind station for a visit's rebind and the tie after a learn.</summary>
    internal static IStationRun StartBind(JourneyContext context) => new BindStation().Start(context);

    /// <summary>Steps 1 to 3 in order.</summary>
    public IEnumerable<ActionHandle?> Run()
    {
        foreach (var h in Rebind()) { yield return h; }

        TurnIns();
        foreach (var h in Spend()) { yield return h; }
    }

    /// <summary>Step 1: the bind station when a respawn proved the bind wrong; the proof is the server's "attuned your spirit" (the facts' <c>BoundAt</c>) after it.</summary>
    public IEnumerable<ActionHandle?> Rebind()
    {
        if (context.Facts.RebindOwed is not { } owed)
        {
            log($"{prefix}: visit step 1, rebind: nothing to do: no bind is read here");
            yield break;
        }

        if (!owed())
        {
            log($"{prefix}: visit step 1, rebind: nothing to do: her bind is not proven wrong");
            yield break;
        }

        log($"{prefix}: visit step 1, rebind: a respawn proved her bind wrong: binding again at the lifestone before anything else");
        var run = StartBind(context);
        while (run.Step(session, session.Clock.Now) == ScenarioStatus.Running)
        {
            yield return null;
        }

        var fields = run.VerdictFields();
        context.Facts.Rebound?.Invoke(fields);
        var after = owed();
        log($"{prefix}: visit step 1, rebind: the bind station ended {fields} ok={(run.Ok ? "yes" : "no")}; check after: bind owed={(after ? "yes" : "no")}");
        if (after)
        {
            log($"{prefix}: WARNING: visit step 1, rebind: the bind is still owed after the bind station (TODO(visit-rebind-failed): the visit goes on, the next home arrival binds again)");
        }
    }

    /// <summary>
    /// Step 2: the turn-ins named by <see cref="JourneyFacts.HomeTurnInsDue"/>. They are made by the autopilot's own home pass, which owns the quest steps' continuations, before it begins any visit; one still due here is named
    /// loudly and the visit goes on.
    /// </summary>
    public void TurnIns()
    {
        if (context.Facts.HomeTurnInsDue is not { } due)
        {
            log($"{prefix}: visit step 2, turn-ins: nothing to do: none are read here");
            return;
        }

        if (due(session) is { } named)
        {
            log($"{prefix}: WARNING: visit step 2, turn-ins: still due at home: {named} (TODO(visit-turn-ins-inside): the home pass makes them, the visit does not)");
            return;
        }

        log($"{prefix}: visit step 2, turn-ins: nothing to do: none wait at home");
    }

    /// <summary>
    /// Step 3 and the second look after the buys: the experience spent by <see cref="XpSpendRule"/> in calls of at most <see cref="LogisticsStation.MaxXpCalls"/>. The summary's pool is the level-up's own (<c>AutopilotScenario.LadderSpend</c>
    /// reads the same table).
    /// </summary>
    public IEnumerable<ActionHandle?> Spend()
    {
        if (_xpUnpriced)
        {
            yield break; // said once a trip (the first call's failure stands)
        }

        var table = XpSpendRule.TableOf(session, context.Dats);
        if (table is null)
        {
            _xpUnpriced = true;
            fail("experience: the session has no XpTable and the journey no dats, so the experience cannot be priced (TODO(m5-logistics-xptable))");
            yield break;
        }

        var before = SpentXp;
        var whyBefore = SpendWhy;

        // M5 7 F3 (D87): the soak mage at level 80 spends by the dance shares and leaves out the skill it never trained. M6 1 b (m6-climber-strength): Strength first until the capacity carries the measured burden (read after
        // the resupply) under the ground's burden_trip_percent (at most 100%); a no-op for a mage whose Strength already carries it (BSD Mage at level 80 runs near 68%).
        // M6 item 14: the ladder's character wears the chest's armour set, so her Strength floor counts the Strength that stands beside her ranks (StandingStrength: the worn pieces' own line, the bot's while its stop applies); any other mage as before.
        var climber = session.State.Policy.PlaysLadder;
        Func<bool>? standingBot = climber ? context.Facts.BuffBotOn ?? (static () => false) : null;
        // M6 14 (m6-caster-spend): the trip's spend buys a held caster's points first as the level-up spend does, so the trip does not spend the pool the points wait for on the shares
        // M6 14 (m6-lore-spend): and her Arcane Lore toward a held piece's ItemDifficulty, read the same way (the station's equip pass has just judged the packs)
        // M6 14 hour load (m6-hour-load): the spend runs before the sale, so the Strength floor leaves out the sell loot she carries (the hour's line takes it to 150% by design)
        var rule = new XpSpendRule(table, context.Log, followLevel: true, burdenTripPercent: context.Dungeon.Supplies.BurdenTripPercent, standingBot: standingBot, casterFacts: climber ? context.Facts.CasterSpend : null, loreFacts: climber ? context.Facts.LoreSpend : null, sellLootBurden: s => CantripRoom.SellLootBurden(s, context.Dungeon, context.Character, context.Spells), runFacts: climber ? context.Facts.RunSpend : null, everyAttribute: climber, everySkill: climber);
        for (var call = 1; call <= LogisticsStation.MaxXpCalls; call++)
        {
            rule.Begin(session);
            while (!rule.Tick())
            {
                yield return null;
            }

            SpentXp += rule.SpentXp;
            Raises += rule.Raises;
            var why = rule.End switch { XpSpendEnd.PoolCoversNothing => "pool-covers-nothing", XpSpendEnd.PlanReached => "plan-reached", _ => rule.End.ToString().ToLowerInvariant() };
            SpendWhy = whyBefore != "none" && SpentXp == before && rule.End == XpSpendEnd.PoolCoversNothing ? whyBefore : why; // M6 14 T: the second look of a trip that spent first finds the pool empty: the first spend's word stands
            log($"{prefix}: experience call {call}: ended {rule.End} ({rule.Fields}){(rule.Skipped > 0 ? $", {rule.Skipped} skipped: {rule.FirstSkip}" : string.Empty)}");
            if (rule.Failure is not null)
            {
                fail($"experience: {rule.Failure}");
                yield break;
            }

            if (rule.End != XpSpendEnd.RaiseCap)
            {
                yield break;
            }
        }

        log($"{prefix}: the experience calls reached their cap of {LogisticsStation.MaxXpCalls}: more may be left for the next trip");
    }
}
