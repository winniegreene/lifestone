using System.Globalization;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.World;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// The corpses of what a quest's fights kill are looted by the hunt's own rule (<see cref="LootRules"/> through the shared <see cref="CorpseLooter"/>; docs/session.md, "Quest kills are looted"). Every quest fight, the step's kill, the defence, a
/// fight in the lane and a pull, ends in <see cref="LootSlain"/>; the skirmish tells the leg each kill (<see cref="ISkirmishHost.Killed"/>). The rule's own limits (burden, value, type, a full pack) are the looter's.
/// </summary>
public abstract partial class QuestStepLeg
{
    /// <summary>How far from where a creature lay its corpse may be found, in metres: a bolt kills from the cast range, and the creature was last seen up to that far from her.</summary>
    public const double KillLootSearchMetres = FightOptions.DefaultLootRadiusMetres;

    /// <summary>
    /// How far from her a corpse may lie and still be walked to: the hunt's own loot radius (<see cref="FightOptions.DefaultLootRadiusMetres"/>, <c>FightScenario.LootRadius</c>: the loot step opens only a corpse within it). A quest runs for speed,
    /// so a corpse farther off is left.
    /// </summary>
    public const double KillLootWalkMetres = FightOptions.DefaultLootRadiusMetres;

    private readonly HashSet<uint> _claimedCorpses = [];

    /// <summary>The corpses she saw the whole inside of and that held nothing of <see cref="WantedFromKills"/>.</summary>
    private readonly HashSet<uint> _nothingWantedIn = [];

    /// <summary>
    /// What the quest takes from creatures and she does not hold yet. The loot of any fight keeps it, whatever its value: such a creature may attack on the walk and be dead before its step begins, and its corpse has the name of any other of
    /// its kind.
    /// </summary>
    private protected virtual IReadOnlyList<uint> WantedFromKills => [];

    /// <summary>True once <paramref name="corpse"/> was open and held nothing of <see cref="WantedFromKills"/>.</summary>
    private protected bool HeldNothingWanted(uint corpse) => _nothingWantedIn.Contains(corpse);

    /// <summary>True while <paramref name="corpse"/> is the open container and every item in it is known.</summary>
    private bool Shown(uint corpse) => S.State.Containers.Viewed is { } v && v.Guid == corpse && v.Entries.All(e => e.Resolved);

    private void NoteWants(uint corpse)
    {
        if (WantedFromKills is { Count: > 0 } wants && Shown(corpse) && !wants.Any(w => InContainer(w, corpse) != 0))
        {
            _nothingWantedIn.Add(corpse);
        }
    }

    private string? _noRoomSaidIn;

    /// <summary>The most seconds one corpse's loot may hold the quest (the walk, the open, the pick-ups at about 2.8 s each, the close). Lifestone's own, the fight's value (<c>FightScenario.LootStep.CorpseSeconds</c>).</summary>
    public const double KillLootSeconds = 120;

    private readonly List<SlainCreature> _slain = [];
    private bool _looting;
    private protected uint? QuestDrop { get; set; }
    private bool _heldLootSaid;

    /// <summary>A creature the skirmish killed and whose corpse is not looted yet.</summary>
    private readonly record struct SlainCreature(uint Guid, string Name, CellFrame At, double Time, CellFrame? ReportedPosition, Victim? Victim);

    void ISkirmishHost.Killed(uint guid, string name)
    {
        ForgetAttacker(name);
        var victim = _victim?.Guid == guid ? _victim : null;
        var reported = S.State.Objects.TryGet(guid, out var o) ? o.Position : null;
        var at = o is not null ? S.Live.At(o) ?? reported : null;
        at ??= victim?.LastSeen ?? S.State.Self.Position;
        if (at is not { } place)
        {
            return;
        }

        HuntTour?.Killed(WcidOf(guid), place.CellId, S.Clock.Now, guid);
        if (victim is not null)
        {
            victim.KilledAt = S.Clock.Now;
            victim.LastSeen = place;
            victim.ReportedPosition = reported;
        }

        if ((QuestDrop is not null || Context.Facts.KillLoot is not null) && !_slain.Exists(kill => kill.Guid == guid))
        {
            _slain.Add(new SlainCreature(guid, name, place, S.Clock.Now, reported, victim));
        }
    }

    /// <summary>
    /// Check, act, check for each kill noted since the last call: its corpse is found (a corpse that never shows is said and left), walked up to within the use range (a refused walk is said and the corpse left), opened (one more open after a
    /// refusal: <c>recovery=kill-loot-open-again</c>), taken from by the rule, and closed. A creature attacking her holds the loot: no looting under fire (docs/autopilot-rules.md); the kills wait, until <see cref="FightOptions.LootRetryWindowSeconds"/> after
    /// the kill. Nothing is done with no rule (<see cref="JourneyFacts.KillLoot"/>) or no kill.
    /// </summary>
    protected IEnumerable<ActionHandle?> LootSlain()
    {
        // A fight on the way to a corpse can add kills. The same queue owns those
        // corpses too, so the fight cannot start another loot walk inside this one.
        var rules = Context.Facts.KillLoot ?? (QuestDrop is null ? null : LootRules.Default);
        if (_looting || _slain.Count == 0 || rules is null)
        {
            yield break;
        }

        _looting = true;
        var before = Teleports;
        try
        {
            while (_slain.Count != 0)
            {
                if (HuntComplete || HuntNeed is { Cash: not null, NeedsCash: false })
                {
                    Log($"loot: {_slain.Count} corpse(s) left: the quest needs no more loot");
                    _slain.Clear();
                    yield break;
                }

                // Best next corpse from her current position, including kills made
                // during a loot approach. Keep other quests in their original order.
                var kill = Hunting && _slain.Count > 1 && S.State.Self.Position is { } here
                    ? _slain.MinBy(k => k.At.ToGlobal().DistanceTo(here.ToGlobal()))
                    : _slain[0];
                if (LiveAttacker() != 0)
                {
                    if (!_heldLootSaid)
                    {
                        _heldLootSaid = true;
                        Log($"loot: held: a creature attacks her; the corpse of '{kill.Name}' waits until the fight is over (no looting under fire)");
                    }

                    yield break;
                }

                _heldLootSaid = false;
                _slain.Remove(kill);
                if (S.Clock.Now - kill.Time > FightOptions.LootRetryWindowSeconds)
                {
                    Log($"loot: the corpse of '{kill.Name}' is left: {S.Clock.Now - kill.Time:0} s since the kill, past the retry window of {FightOptions.LootRetryWindowSeconds:0} s");
                    continue;
                }

                foreach (var h in LootCorpseOf(kill, rules)) { yield return h; }

                foreach (var h in TakeUpFound()) { yield return h; }

                if (Teleports != before)
                {
                    _slain.Clear();
                    Log("loot: left the corpses at the entrance after a server move");
                    yield break;
                }
            }
        }
        finally
        {
            _looting = false;
        }
    }

    private WeaponExchange? _found;

    /// <summary>A better weapon or shield of the packs goes into the hands (<see cref="WeaponExchange.TakeUp"/>): at the corpse that gave it, or before the next fight when he was attacked there.</summary>
    private IEnumerable<ActionHandle?> TakeUpFound()
    {
        _found ??= new WeaponExchange(Log, text => Warn(Stage, text));
        while (_found.TakeUp(S, S.Clock.Now, Context.Dungeon.Name, () => LiveAttacker() != 0)) { yield return null; }
    }

    private IEnumerable<ActionHandle?> LootCorpseOf(SlainCreature kill, LootRules rules)
    {
        var c = CultureInfo.InvariantCulture;
        var started = S.Clock.Now;
        var before = Teleports;
        bool StopLoot() => Teleports != before || LiveAttacker() != 0 || HuntComplete || S.Clock.Now - started > KillLootSeconds;

        uint corpse = 0;
        while (!StopLoot()
            && (corpse = CorpseSearch.Find(S.State, kill.Name, kill.At, kill.Time, CorpseSeconds, KillLootSearchMetres,
                _claimedCorpses.Contains, kill.ReportedPosition)) == 0
            && CorpseSearch.Waiting(S.Clock.Now, kill.Time, CorpseSeconds))
        {
            yield return null;
        }

        if (StopLoot())
        {
            yield break;
        }

        if (corpse == 0)
        {
            Log(string.Create(c, $"loot: no '{MageLootRules.CorpseNameOf(kill.Name)}' within {KillLootSearchMetres:0} m of where '{kill.Name}' 0x{kill.Guid:X8} died appeared within {CorpseSeconds:0} s: left"));
            yield break;
        }

        _claimedCorpses.Add(corpse);
        if (kill.Victim is { } victim)
        {
            victim.Corpse = corpse;
        }

        var corpseName = NameOf(corpse);

        if (PackTakesNothing() is { } full)
        {
            if (_noRoomSaidIn != Stage)
            {
                _noRoomSaidIn = Stage;
                Log($"loot: no walk to any corpse in this step: {full}");
            }

            yield break;
        }

        // Loot on the way to the next pickup while the next gate still needs
        // sale proceeds. Bound the detour by walk time as well as loot radius:
        // two adjacent rooms may be separated by a long loop through the stairs.
        var away = Distance(corpse);
        var step = Collecting && away > HuntScenario.CorpseReachMetres;
        if (step && HuntNeed is not { NeedsCash: true })
        {
            Log($"loot: leaving '{corpseName}' at {away:0.0} m outside corpse reach while collecting quest items");
            yield break;
        }

        if (away > KillLootWalkMetres)
        {
            Log(string.Create(c, $"loot: '{corpseName}' 0x{corpse:X8} is {Distance(corpse):0.0} m away, past the hunt's loot radius of {KillLootWalkMetres:0} m (FightOptions.DefaultLootRadiusMetres): left, the quest runs for speed"));
            yield break;
        }

        if (S.State.Self.Position is { } here && S.State.Objects.TryGet(corpse, out var lying) && lying.Position is { } lies && OffHerLevel(in here, in lies))
        {
            Log(string.Create(c, $"loot: '{corpseName}' 0x{corpse:X8} lies on another level (z {lies.Frame.Origin.Z:0.0}, she stands at z {here.Frame.Origin.Z:0.0}): left, the quest runs for speed"));
            yield break;
        }

        Say(AutopilotPlain.LootsTheKill(kill.Name));
        Log(string.Create(c, $"loot: '{corpseName}' 0x{corpse:X8} is {Distance(corpse):0.0} m away; taking from it by the rule: {rules.Describe()}"));
        if (away > HuntScenario.CorpseReachMetres && S.State.Objects.TryGet(corpse, out var o) && S.Live.PlaceOf(o) is { } p)
        {
            var walkStarted = S.Clock.Now;
            bool EndApproach() => StopLoot() || (step && (S.Clock.Now - walkStarted >= 3 || HuntNeed is not { NeedsCash: true }));
            foreach (var h in TravelFightingBack(new TravelRequest(Destination(corpseName, p.CellId, p.Origin), TravelPurpose.Cell, corpse, HuntScenario.CorpseReachMetres, UseReach: UseReachMetres), corpseName, optional: true, finished: EndApproach)) { yield return h; }
            // A clear approach can hand the last metre to the server's Use
            // chain without moving our body. Only a completed approach may do so.
            if (step && (EndApproach() || Distance(corpse) > HuntScenario.CorpseReachMetres + 1))
            {
                yield break;
            }

            if (LastTravelFailure is { } refused)
            {
                Log($"loot: the walk to '{corpseName}' was refused ({refused}): the corpse is left");
                yield break;
            }
        }

        var opened = false;
        for (var attempt = 0; attempt < 2 && !opened; attempt++)
        {
            if (StopLoot())
            {
                yield break;
            }

            if (attempt == 1)
            {
                Recoveries++;
                Log($"recovery=kill-loot-open-again: '{corpseName}' is still closed. Retrying once.");
            }

            var open = S.Actions.OpenContainer(corpse, ActionSource.Host);
            yield return open;
            if (Teleports != before) yield break;
            Log($"loot: OpenContainer {corpseName} (0x{corpse:X8}) from {Distance(corpse):0.0} m: {Describe(open)}");
            // Busy is a definitive refusal. Don't wait for a container event
            // from that request. Retain the existing single retry.
            var wait = open.Outcome is { Code: WeenieErrorText.YoureTooBusy } || attempt > 0 ? 1 : AfterSeconds;
            foreach (var h in Until(() => StopLoot() || (S.State.Containers.Viewed is { } v && v.Guid == corpse), wait)) { yield return h; }

            opened = S.State.Containers.Viewed is { } viewed && viewed.Guid == corpse;
        }

        if (!opened)
        {
            Log($"loot: '{corpseName}' did not open after the one more Open: the corpse is left");
            yield break;
        }

        foreach (var h in Until(() => StopLoot() || Shown(corpse), CorpseLooter.UnresolvedCapSeconds)) { yield return h; }

        NoteWants(corpse);

        if (!StopLoot() && S.State.Containers.Viewed is { } contents && contents.Guid == corpse)
        {
            var reads = contents.Entries.Where(e => e.Resolved && S.State.Objects.TryGet(e.Guid, out var item) && MageLootRules.NeedsGearRead(S.State, item))
                .Select(e => S.Actions.Identify(e.Guid, ActionSource.Host)).ToList();
            if (reads.Count > 0)
            {
                foreach (var h in Until(() => StopLoot() || S.State.Containers.ViewedGuid != corpse || reads.All(r => r.Outcome is not null), MageLootRules.AppraiseSeconds)) { yield return h; }
            }
        }

        if (S.State.Containers.ViewedGuid != corpse)
        {
            Log($"loot: the view of '{corpseName}' closed before appraisal finished");
            yield break;
        }

        LootRules? judged = null;
        try
        {
            judged = JudgeCorpse(corpse, corpseName);
        }
        catch (InvalidOperationException ex) when (QuestDrop is null)
        {
            // A side fight's optional sale loot must never strand an errand. Keep the
            // failure visible with the full cause. Do not retry with a take-all rule.
            Log($"loot: skipping optional corpse 0x{corpse:X8} after appraisal: {ex}");
        }
        if (judged is null)
        {
            if (S.State.Containers.ViewedGuid == corpse)
                yield return S.Actions.CloseContainer(corpse, ActionSource.Host);
            yield break;
        }
        var looter = new CorpseLooter(Context.Log, "station", corpse, judged);

        // Check before Step: it may settle a pickup and send the next one in the same turn.
        while (!StopLoot() && looter.Step(S, S.Clock.Now) == LootStatus.Running)
        {
            yield return null;
        }

        if (!looter.IsDone)
        {
            looter.Abandon(LiveAttacker() != 0 ? "attacked" : HuntComplete ? "hunt-complete" : "time");
        }

        var drainFrom = S.Clock.Now;
        while (S.Clock.Now - drainFrom < CorpseLooter.DrainSeconds)
        {
            var pending = PickUpGate.HoldClose(S, corpse, looter, putOff: true, out _);
            if (!pending && !looter.IsDraining)
            {
                break;
            }

            looter.Step(S, S.Clock.Now);
            yield return null;
        }

        if (judged is MageLootPlan plan)
        {
            plan.ProtectUpgrades(S.State);
        }

        Log($"loot: '{corpseName}' done ({looter.StoppedBy}): {looter.Summary}");
        if (S.State.Containers.ViewedGuid == corpse)
        {
            var close = S.Actions.CloseContainer(corpse, ActionSource.Host);
            yield return close;
            Log($"loot: CloseContainer {corpseName}: {Describe(close)}");
        }
    }

    /// <summary>
    /// Null when the pack can take something: a free slot in the main pack and burden under the capacity. Else the reason, and no corpse is walked to (a burden of the capacity or more refuses every item but pyreals, <see cref="LootContext"/>).
    /// </summary>
    /// <summary>The burden the quest's loot may reach: <see cref="LootLoadPercent"/> of the capacity.</summary>
    private int LoadLine(int capacity) => (int)Math.Min(int.MaxValue, (long)capacity * LootLoadPercent / 100);

    private string? PackTakesNothing()
    {
        var load = LootContext.Of(S.State);
        var free = Quartermaster.PackView.MainPackFree(S.State);
        if (free <= 0)
        {
            return "the main pack has no free slot";
        }

        var line = LoadLine(load.Capacity);
        return load.Capacity > 0 && load.Burden >= line ? string.Create(CultureInfo.InvariantCulture, $"burden {load.Burden} is at {LootLoadPercent}% of the capacity {load.Capacity}") : null;
    }

    /// <summary>
    /// The hunt's own judgement of the corpse's items: the mage's value-per-burden rule (<see cref="MageLootRules.Plan"/>, as <c>FightScenario</c>'s loot plan) over what the open corpse shows, in place of a rule that takes anything. Her
    /// light, valuable finds are taken; a heavy, cheap one is left. Without the open view, the caller's rule stands.
    /// </summary>
    private LootRules JudgeCorpse(uint corpse, string corpseName)
    {
        var state = S.State;
        if (state.Containers.Viewed is not { } view || view.Guid != corpse)
        {
            return Context.Facts.KillLoot ?? LootRules.Default;
        }

        // Quest kills use the same vendor prices and [Loot] line as a hunt here.
        // The quest still owns its cash hold and carrying limit.
        // The launcher's placeholder can be Holtburg Outskirts even at level 94.
        // Its low-level prices do not apply in the open country or a quest dungeon.
        var actual = state.Self.Position is { } here
            ? Context.Grounds.FirstOrDefault(g => g.InLandblocks(here.CellId))
                ?? (Context.Dungeon.InLandblocks(here.CellId) ? Context.Dungeon : null)
            : null;
        var ground = actual ?? Context.Dungeon;
        var judge = new MageLootRules(new MageLootThresholds { Buyers = ground.LootBuyers, KeepAside = KeepAsideRule.For(ground, state.Policy), KeepScroll = WantedFromKills is { Count: > 0 } wants ? FightScenario.WantHook(wants, new HashSet<uint>(), _ => null) : null }, Context.Spells)
            .WithLiveFloors(state, actual?.Key, quest: true);

        var items = judge.ReadCorpse(state, view, () => Wardrobe.For(state).JudgeWithTerms(ground, Context.Spells, out _),
            (item, _, _) =>
            {
                if (item.Weenie.ValidLocations == GrowingEquipment.CloakSlot && state.Policy.WarLadder)
                    Log(GrowingEquipment.CloakReview(state, item));
            });
        if (QuestDrop is { } want)
        {
            if (Context.Facts.KillLoot is null) items.RemoveAll(i => i.Wcid != want);
            for (var i = 0; i < items.Count; i++)
                if (items[i].Wcid == want && !items[i].Held)
                    items[i] = items[i] with { KeepAside = MageLootRules.QuestWantPrefix + want };
        }
        var load = LootContext.Of(state);
        var limit = LoadLine(load.Capacity);
        if (HuntNeed is { NeedsCash: true, Cash: { } budget })
        {
            judge = judge.WithCashTarget(budget.Short, limit - load.Burden);
        }

        var plan = judge.Plan(corpseName, state.Self.Name, items, load.Burden, limit, Quartermaster.PackView.MainPackFree(state), stonesWanted: ItemManaKeeper.StonesWanted(state), stoneBar: ItemManaKeeper.StoneBar(state));
        Quartermaster.SalvageGoals.For(state).Ledger.Plan(state, corpse, items, plan.Kept, line => Log(line));
        Log($"loot: plan for 0x{corpse:X8} by the hunt's rule (burden {load.Burden} of {load.Capacity}{(LootLoadPercent == 100 ? string.Empty : $", the line {LootLoadPercent}%")}): {plan.Summary()}");
        return plan;
    }
}
