using System.Numerics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The corpses of what a quest's fights kill are looted by the shared rule (<see cref="CorpseLooter"/> with <see cref="LootRules"/>, the hunt's own; HuntScenarioTests.Corpse proves the hunt side): the defence on a quest walk and a step's kill
/// are the two callers here, over the stand-in ACE of <see cref="QuestRig"/>. Live 2026-12-10 18:40 to 19:06 UTC, 61 killing blows of the quest stations took nothing.
/// </summary>
public sealed class QuestKillLootTests
{
    private const uint Reaver = 0x80001950;
    private const string ReaverName = "Jungle Reaver";
    private const uint Corpse = 0x80001960;
    private const uint Drop = 0x80001961;
    private const uint DropWcid = 8800;
    private const uint Npc = 0x7F68200D;

    private static QuestPlace Room => new(QuestRig.HomeCell, new Vector3(89, 12, 94), "her room");

    private static QuestThing Brighteyes => new(22642, "Brighteyes, the Tailor");

    private static QuestRig Rig(uint dropValue = 500, ushort dropBurden = 10, string prefix = "Corpse of ", float corpseUp = 0, bool attackAtOpen = false, float corpseOffset = 0, uint dropClass = DropWcid)
    {
        var rig = new QuestRig();
        rig.Npc(Npc, Brighteyes.Name, 22642, QuestRig.HomeCell, new Vector3(90, 12, 94));
        rig.Armed([.. ArenaProfile.LineNamed(ArenaProfile.WarLineName)!.Spells.Select(b => (ushort)b.Id)]);
        rig.CastAt = (_, target) =>
        {
            var at = rig.R.H.State.Objects.TryGet(target, out var o) ? o.Position : null;
            rig.Kill(target);
            if (at is { } where)
            {
                var basis = ReducerHarness.Create(Corpse, ReducerHarness.Stamps(), new AcPosition(where.CellId, where.Origin + new Vector3(corpseOffset, 0, corpseUp), Quaternion.Identity), name: prefix + ReaverName);
                rig.R.H.R.Reducer.OnCreateObject(rig.R.H.R.Context, basis with { Weenie = basis.Weenie with { Name = prefix + ReaverName, ObjectDescriptionFlags = WorldObjectTable.CorpseFlag, ItemType = 0x800000 } }, isUpdate: false);
                rig.OnOpen[Corpse] = () =>
                {
                    if (attackAtOpen)
                    {
                        rig.Attacker(0x80001951, "Drudge Skulker", 4f);
                    }

                    rig.ChestOpens(Corpse, Drop); // ACE's order: the 0196 names the entry, then its CreateObject arrives (the looter waits for it)
                    var item = ReducerHarness.Create(Drop, ReducerHarness.Stamps(), null, name: "a drop");
                    rig.R.H.R.Reducer.OnCreateObject(rig.R.H.R.Context, item with { Weenie = item.Weenie with { Name = "a drop", Header = WeenieHeaderFlags.Container | WeenieHeaderFlags.Value | WeenieHeaderFlags.Burden, ContainerId = Corpse, WeenieClassId = dropClass, ItemType = dropClass == 42635 ? 0x800u : 0x1u, Value = dropValue, Burden = dropBurden } }, isUpdate: false);
                };
            }
        };

        return rig;
    }

    private static JourneyContext Context(QuestRig rig, bool lootOn)
    {
        var context = rig.Context();
        context.Facts.KillLoot = lootOn ? LootRules.Default : null;
        return context;
    }

    private static string Trace(QuestRig rig) => string.Join(" | ", rig.R.H.Log.Lines.Where(l => l.Contains("loot", StringComparison.Ordinal) || l.Contains("kill", StringComparison.Ordinal)).Take(40));

    private sealed class Probe(JourneyContext context, bool collecting = false, bool shortOfCash = false, uint? wanted = null) : QuestStepLeg("kill-loot-probe", context)
    {
        private protected override bool Collecting => collecting;

        private protected override QuestHoldCashRule.Status? HuntNeed => shortOfCash
            ? new(default, new GateCashRead("next", "next", null, 5000, 0, 0, 0, []), false)
            : null;

        protected override IEnumerable<ActionHandle?> Script()
        {
            QuestDrop = wanted;
            var here = S.State.Self.Position!.Value;
            foreach (var h in KillOne(236, ReaverName, here.CellId, here.Origin, new Victim())) { yield return h; }
        }
    }

    /// <summary>A swordsman's leg: the loot of a kill, or two fights with a creature on him before the first.</summary>
    private sealed class SwordsmanProbe(JourneyContext context, QuestRig rig, HandsServer server, bool attacked) : QuestStepLeg("swordsman-probe", context)
    {
        /// <summary>What he held after the loot, or as each fight began.</summary>
        public List<string> Held { get; } = [];

        protected override IEnumerable<ActionHandle?> Script()
        {
            if (!attacked)
            {
                ((ISkirmishHost)this).Killed(Reaver, ReaverName);
                foreach (var h in LootSlain()) { yield return h; }

                Held.Add(server.Hands);
                yield break;
            }

            const uint Drudge = 0x80001951;
            rig.Attacker(Drudge, "Drudge Skulker", 4f);
            foreach (var h in Until(() => LiveAttacker() != 0, 3)) { yield return h; }

            foreach (var h in ReadyToFight()) { yield return h; }

            Held.Add(server.Hands);
            rig.Kill(Drudge);
            foreach (var h in Until(() => LiveAttacker() == 0, 3)) { yield return h; }

            foreach (var h in ReadyToFight()) { yield return h; }

            Held.Add(server.Hands);
        }
    }

    /// <summary>
    /// The swordsman takes a better sword off the corpse of a quest's kill and has it in hand before the leg's next fight, as on a hunt. While a creature is on him he fights with what he holds, and takes the sword up before the
    /// fight after.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_better_sword_of_a_quests_kill_is_in_his_hand_before_the_next_fight(bool attacked)
    {
        var rig = new QuestRig();
        rig.R.H.Describe(SwordsmanSheet.Description());
        rig.R.H.State.Policy = Policies.Swordsman();
        var hands = new HandsServer(rig.R);
        hands.Wear(HandItem.AcademyDirk);
        var audit = new HandsRun(); // as a run's start reads what he holds
        while (audit.Step(rig.Session, rig.Now) == HandsStatus.Running)
        {
            Tick();
        }

        var sword = new HandItem("Broad Sword", 31133, 0x1, EquipMask.MeleeWeapon, 450, 40, 20, 44) { Ints = new Dictionary<uint, int> { [47] = 6, [353] = 2 }, Value = 10 };
        if (attacked)
        {
            rig.R.Api.Identify(hands.Give(sword), ActionSource.Automation);
            Tick();
        }
        else
        {
            rig.Corpse(Corpse, ReaverName, 1.6f);
            rig.OnOpen[Corpse] = () =>
            {
                rig.ChestOpens(Corpse, hands.Next);
                hands.Give(sword, Corpse);
            };
        }

        var leg = new SwordsmanProbe(Context(rig, true), rig, hands, attacked);
        var (_, status) = rig.Run(leg, pump: hands.Pump);

        Assert.True(status == ScenarioStatus.Succeeded, Trace(rig));
        Assert.Equal(attacked ? ["Academy Dirk", "Broad Sword"] : ["Broad Sword"], leg.Held);
        Assert.Single(rig.R.H.Log.Lines, l => l.Contains("choose 'Broad Sword'", StringComparison.Ordinal));

        void Tick()
        {
            rig.R.Tick(0.25);
            hands.Pump();
            rig.R.Tick();
        }
    }

    private sealed class QueuedLootProbe(JourneyContext context) : QuestStepLeg("queued-loot-probe", context)
    {
        public double DrainSeconds { get; private set; }

        protected override IEnumerable<ActionHandle?> Script()
        {
            var skirmish = (ISkirmishHost)this;
            skirmish.Killed(Reaver, ReaverName);
            skirmish.Killed(Reaver + 1, ReaverName);
            skirmish.Killed(Reaver + 2, ReaverName);
            var afterFight = S.Clock.Now + CorpseSeconds + 1;
            foreach (var h in Until(() => S.Clock.Now >= afterFight, CorpseSeconds + 2)) { yield return h; }

            var started = S.Clock.Now;
            foreach (var h in LootSlain()) { yield return h; }

            DrainSeconds = S.Clock.Now - started;
        }
    }

    [Fact]
    public void Old_searches_finish_back_to_back_and_a_visible_corpse_is_still_looted_once()
    {
        var rig = Rig();
        rig.Corpse(Corpse, ReaverName, 1.6f);
        rig.OnOpen[Corpse] = () => rig.ChestOpens(Corpse);
        var run = new QueuedLootProbe(Context(rig, true));

        var (_, status) = rig.Run(run);

        Assert.True(status == ScenarioStatus.Succeeded, Trace(rig));
        Assert.Single(rig.Events, e => e == $"use:{Corpse:X8}");
        Assert.Equal(2, rig.R.H.Log.Lines.Count(line => line.Contains("loot: no 'Corpse of Jungle Reaver'", StringComparison.Ordinal)));
        Assert.InRange(run.DrainSeconds, 0, QuestStepLeg.CorpseSeconds);
    }

    [Theory]
    [InlineData(1.6f, true)]
    [InlineData(2.0f, true)]
    [InlineData(2.5f, false)]
    public void While_collecting_items_only_corpses_in_hunting_reach_are_opened(float distance, bool take)
    {
        var rig = Rig();
        rig.Creature(Reaver, ReaverName, distance);
        var run = new Probe(Context(rig, true), collecting: true);

        var (_, status) = rig.Run(run, maxSeconds: 600);

        Assert.True(status == ScenarioStatus.Succeeded, Trace(rig));
        Assert.Equal(take, rig.Events.Contains($"pick-up:{Drop:X8}"));
        Assert.DoesNotContain(rig.R.H.Log.Lines, line => line.Contains("travel to Corpse of", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(2.5f, true)]
    [InlineData(3.2f, true)]
    [InlineData(10f, true)]
    [InlineData(16f, false)]
    public void A_shopping_shortfall_allows_a_quick_loot_walk_inside_the_loot_radius_during_collection(float distance, bool take)
    {
        // The creature must be in cast range, otherwise the kill walks closer
        // before the corpse appears and we would test a different distance.
        var castAt = Math.Min(distance, 10);
        var rig = Rig(corpseOffset: distance - castAt);
        rig.Creature(Reaver, ReaverName, castAt);
        var (_, status) = rig.Run(new Probe(Context(rig, true), collecting: true, shortOfCash: true));
        Assert.True(status == ScenarioStatus.Succeeded, Trace(rig));
        Assert.Equal(take, rig.Events.Contains($"pick-up:{Drop:X8}"));
        Assert.Equal(take, rig.Travel.Requests.Any(request => request.ObjectGuid == Corpse));
    }

    [Fact]
    public void A_clear_hand_over_at_two_and_a_half_metres_opens_the_corpse_and_retries_busy_promptly()
    {
        var rig = Rig();
        rig.Travel.HandOverToUse = true;
        rig.Creature(Reaver, ReaverName, 2.5f);
        var opens = new List<double>();
        rig.CastAt = (_, target) =>
        {
            rig.Kill(target);
            rig.Corpse(Corpse, ReaverName, 2.5f);
            rig.OnOpen[Corpse] = () =>
            {
                opens.Add(rig.Now);
                if (opens.Count == 1)
                {
                    rig.R.UseDone(WeenieErrorText.YoureTooBusy);
                }
                else
                {
                    rig.ChestOpens(Corpse);
                }
            };
        };
        var (_, status) = rig.Run(new Probe(Context(rig, true), collecting: true, shortOfCash: true));
        Assert.True(status == ScenarioStatus.Succeeded, Trace(rig));
        Assert.Equal(2, opens.Count);
        Assert.InRange(opens[1] - opens[0], 1, 3);
        Assert.Contains($"close:{Corpse:X8}", rig.Events);
    }

    [Fact]
    public void A_short_loot_step_cannot_hold_up_collection_for_a_blocked_walk()
    {
        var rig = Rig();
        rig.Creature(Reaver, ReaverName, 2.5f);
        rig.Travel.RunningSteps = _ => int.MaxValue;
        var (_, status) = rig.Run(new Probe(Context(rig, true), collecting: true, shortOfCash: true));
        Assert.True(status == ScenarioStatus.Succeeded, Trace(rig));
        Assert.Single(rig.Travel.Requests, request => request.ObjectGuid == Corpse);
        Assert.DoesNotContain($"use:{Corpse:X8}", rig.Events);
    }

    [Fact]
    public void A_previous_kill_with_the_same_name_does_not_take_the_new_corpses_place()
    {
        const uint old = 0x80001966;
        var rig = Rig();
        rig.Corpse(old, ReaverName, 4f);
        rig.R.Tick(QuestStepLeg.CorpseSeconds + 5);
        rig.Creature(Reaver, ReaverName, 4f);
        rig.CastAt = (_, target) =>
        {
            rig.Kill(target);
            rig.After(1, () => rig.Corpse(Corpse, ReaverName, 4f));
            rig.OnOpen[Corpse] = () => rig.ChestOpens(Corpse);
        };

        var (_, status) = rig.Run(new Probe(Context(rig, true)));

        Assert.True(status == ScenarioStatus.Succeeded, Trace(rig));
        Assert.Contains($"use:{Corpse:X8}", rig.Events);
        Assert.DoesNotContain($"use:{old:X8}", rig.Events);
    }

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(true, true, true)]
    [InlineData(false, true, true)]
    public void An_unlisted_quest_walk_filters_cheap_goods_but_still_collects_the_objective(bool loot, bool wanted, bool take)
    {
        var rig = Rig(dropValue: 383, dropBurden: 35);
        rig.R.PrivateInt(PlayerQualities.LevelProperty, 95);
        rig.R.H.State.Policy = Policies.Of("plays_as = climber", "[Loot]", "tusker-armory = 12500, 10");
        rig.Creature(Reaver, ReaverName, 1.6f);
        var context = Context(rig, loot).WithDungeon(GroundCatalog.Get("dryreach-tumerok-siege"));

        var (_, status) = rig.Run(new Probe(context, wanted: wanted ? DropWcid : null));

        Assert.True(status == ScenarioStatus.Succeeded, Trace(rig));
        Assert.Equal(take, rig.Events.Contains($"pick-up:{Drop:X8}"));
    }

    [Theory]
    [InlineData(42635u)]
    [InlineData(38456u)]
    [InlineData(38917u)]
    [InlineData(37363u)]
    [InlineData(37301u)]
    [InlineData(37155u)]
    [InlineData(28719u)]
    public void Mage_reserves_survive_the_vendor_floor_even_away_from_their_quest(uint wcid)
    {
        var rig = Rig(dropValue: 10000, dropClass: wcid);
        rig.R.PrivateInt(PlayerQualities.LevelProperty, 95);
        rig.R.H.State.Policy = Policies.Of("plays_as = climber", "[Loot]", "tusker-armory = 21000, 20");
        rig.Creature(Reaver, ReaverName, 1.6f);
        var context = Context(rig, true).WithDungeon(GroundCatalog.Get("tusker-armory"));
        var (_, status) = rig.Run(new Probe(context));
        Assert.True(status == ScenarioStatus.Succeeded, Trace(rig));
        Assert.True(rig.Events.Contains($"pick-up:{Drop:X8}"), Trace(rig));
        Assert.True(rig.R.H.State.Objects.TryGet(Drop, out var item));
        Assert.NotNull(ResupplyRun.QuestKeepReason(item, null, ResupplyRun.QuestItemWcids));
    }

    [Theory]
    [InlineData(0x5B9C000Au, 1207u, 45, false)]
    [InlineData(0x02AA022Fu, 500u, 10, false)]
    [InlineData(0x02AA022Fu, 20000u, 10, true)]
    public void Travel_fights_do_not_inherit_the_launchers_Holtburg_prices(uint cell, uint value, ushort burden, bool take)
    {
        var rig = Rig(dropValue: value, dropBurden: burden);
        rig.Put(cell, new Vector3(42, 28, 0));
        rig.R.PrivateInt(PlayerQualities.LevelProperty, 94);
        rig.R.H.State.Policy = Policies.Of("plays_as = climber", "[Loot]", "holtburg-outskirts = 0, 9", "tusker-armory = 12500, 10");
        rig.Creature(Reaver, ReaverName, 1.6f);
        var context = Context(rig, true).WithDungeon(GroundCatalog.Get("holtburg-outskirts"));
        var (_, status) = rig.Run(new Probe(context));
        Assert.True(status == ScenarioStatus.Succeeded, Trace(rig));
        Assert.Equal(take, rig.Events.Contains($"pick-up:{Drop:X8}"));
        Assert.DoesNotContain(rig.R.H.Log.Lines, l => l.Contains("skipping optional corpse", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(837, 550, false)]
    [InlineData(4000, 50, true)]
    public void Quest_loot_uses_the_dungeons_configured_vendor_payout_per_burden(uint value, ushort burden, bool take)
    {
        var rig = Rig(dropValue: value, dropBurden: burden);
        rig.Put(((uint)GroundCatalog.Get("holtburg-redoubt").Landblocks[0] << 16) | 0x100u, new Vector3(42, 28, 0));
        rig.R.H.State.Policy = Policies.Of("plays_as = climber", "[Loot]", "holtburg-redoubt = 0, 9");
        rig.Creature(Reaver, ReaverName, 1.6f);
        var context = Context(rig, true).WithDungeon(GroundCatalog.Get("holtburg-redoubt"));

        var (_, status) = rig.Run(new Probe(context, collecting: true));

        Assert.True(status == ScenarioStatus.Succeeded, Trace(rig));
        Assert.Equal(take, rig.Events.Contains($"pick-up:{Drop:X8}"));
    }

    [Fact]
    public void A_defence_on_a_quest_walk_takes_the_corpses_loot_by_the_rule()
    {
        var rig = Rig();
        var first = true;
        rig.Travel.RunningSteps = r =>
        {
            if (!first || r.Destination.Name != "her room")
            {
                return 0;
            }

            first = false;
            rig.Attacker(Reaver, ReaverName, 3f);
            return int.MaxValue;
        };
        var run = new QuestRun(Context(rig, true), QuestRig.Quest("test-go", new QuestDone(null, "never said", null), null, QuestRig.Step(0, QuestStepKind.Go, "to Brighteyes", place: Room, target: Brighteyes), QuestRig.Step(1, QuestStepKind.Talk, "her intro", target: Brighteyes)), JourneyPlans.FromHome, null, "0-0");

        var (_, status) = rig.Run(run, maxSeconds: 900);

        Assert.True(status == ScenarioStatus.Succeeded, Trace(rig));
        Assert.True(rig.Events.Contains($"pick-up:{Drop:X8}"), Trace(rig) + " || " + string.Join(",", rig.Events));
        Assert.Contains(rig.R.H.Log.Lines, l => l.Contains("loot: taking 'a drop'", StringComparison.Ordinal));
        Assert.Contains($"close:{Corpse:X8}", rig.Events);
    }

    [Fact]
    public void An_attack_during_open_prevents_even_the_first_pickup_and_closes_the_corpse()
    {
        var rig = Rig(attackAtOpen: true);
        rig.Creature(Reaver, ReaverName, 4f);
        var (_, status) = rig.Run(new Probe(Context(rig, true)));

        Assert.True(status == ScenarioStatus.Succeeded, Trace(rig));
        Assert.DoesNotContain($"pick-up:{Drop:X8}", rig.Events);
        Assert.Contains($"close:{Corpse:X8}", rig.Events);
    }

    [Theory]
    [InlineData("Drudge Skulker")]
    [InlineData(ReaverName)]
    public void Fighting_on_a_corpse_walk_finishes_the_first_corpse_before_the_new_kill(string secondName)
    {
        const uint second = 0x80001952;
        const uint otherCorpse = 0x80001962;
        var rig = Rig();
        var kill = rig.CastAt!;
        rig.CastAt = (spell, target) =>
        {
            if (target == Reaver)
            {
                kill(spell, target);
                return;
            }

            rig.Kill(target);
            rig.After(0.75, () => rig.Corpse(otherCorpse, secondName, 5f));
            rig.OnOpen[otherCorpse] = () => rig.ChestOpens(otherCorpse);
        };

        rig.Travel.RunningSteps = request =>
        {
            if (rig.Travel.Requests.Count == 1)
            {
                rig.Attacker(Reaver, ReaverName, 8f);
                return int.MaxValue;
            }

            if (request.ObjectGuid == Corpse && rig.Travel.Requests.Count == 2)
            {
                rig.Attacker(second, secondName, 5f);
                return int.MaxValue;
            }

            return 0;
        };
        var quest = QuestRig.Quest("test-two", new QuestDone(null, "never said", null), null,
            QuestRig.Step(0, QuestStepKind.Go, "to her room", place: Room),
            QuestRig.Step(1, QuestStepKind.Talk, "never reached", target: Brighteyes));
        var (_, status) = rig.Run(new QuestRun(Context(rig, true), quest, JourneyPlans.FromHome, null, "0-0"));

        Assert.True(status == ScenarioStatus.Succeeded, Trace(rig));
        Assert.Single(rig.Events, e => e == $"use:{Corpse:X8}");
        var firstClosed = rig.Events.IndexOf($"close:{Corpse:X8}");
        var secondOpened = rig.Events.IndexOf($"use:{otherCorpse:X8}");
        Assert.True(firstClosed >= 0 && secondOpened > firstClosed, string.Join(", ", rig.Events) + Trace(rig));
        Assert.Single(rig.Events, e => e == $"pick-up:{Drop:X8}");
    }

    [Theory]
    [InlineData("Corpse of ")]
    [InlineData("Treasure of ")]
    public void A_steps_kill_takes_the_corpses_loot_by_the_same_rule(string prefix)
    {
        var rig = Rig(prefix: prefix);
        rig.Creature(Reaver, ReaverName, 4f);
        var run = new Probe(Context(rig, true));

        var (_, status) = rig.Run(run, maxSeconds: 600);

        Assert.True(status == ScenarioStatus.Succeeded, run.Failure + " | " + Trace(rig));
        Assert.True(rig.Events.Contains($"pick-up:{Drop:X8}"), Trace(rig) + " || " + string.Join(",", rig.Events));
        Assert.Contains(rig.R.H.Log.Lines, l => l.Contains("loot: taking 'a drop'", StringComparison.Ordinal));
    }

    /// <summary>A corpse a level under her is left, not walked to by the stairs (sprint m6r17, 2026-12-16T12:53:26 UTC: an 87 m walk to one).</summary>
    [Fact]
    public void A_corpse_on_another_level_is_left()
    {
        var rig = Rig(corpseUp: -6f);
        rig.Creature(Reaver, ReaverName, 4f);

        var (_, status) = rig.Run(new Probe(Context(rig, true)), maxSeconds: 600);

        Assert.True(status == ScenarioStatus.Succeeded, Trace(rig));
        Assert.Single(rig.Lines("lies on another level"));
        Assert.DoesNotContain($"pick-up:{Drop:X8}", rig.Events);
    }

    /// <summary>The hunt's value-against-burden rule (<see cref="MageLootRules"/>) on a quest's corpse; live 20:29 to 20:44 UTC a Large Round Shield (burden 1380) and a Leather Vest (411) were taken and the pack filled.</summary>
    [Theory]
    [InlineData(500u, 10, true)]
    [InlineData(100u, 1380, false)]
    [InlineData(150u, 411, false)]
    public void A_light_valuable_item_is_taken_and_a_heavy_cheap_one_is_left(uint value, int burden, bool taken)
    {
        var rig = Rig(value, (ushort)burden);
        rig.Creature(Reaver, ReaverName, 4f);
        var run = new Probe(Context(rig, true));

        var (_, status) = rig.Run(run, maxSeconds: 600);

        Assert.True(status == ScenarioStatus.Succeeded, run.Failure + " | " + Trace(rig));
        Assert.True(rig.Events.Contains($"pick-up:{Drop:X8}") == taken, Trace(rig) + " || " + string.Join(",", rig.Events));
        Assert.Contains($"close:{Corpse:X8}", rig.Events);
    }

    /// <summary>A pack with no slot free takes nothing: the corpse is not walked to or opened, and one line says so for the step.</summary>
    [Fact]
    public void A_full_pack_walks_to_no_corpse()
    {
        var rig = Rig();
        for (uint i = 0; i < 102; i++)
        {
            rig.ValuedItem(0x80002000 + i, 9000 + i, "filler " + i, 0x1, 1, 1);
        }

        rig.Creature(Reaver, ReaverName, 4f);
        var run = new Probe(Context(rig, true));

        var (_, status) = rig.Run(run, maxSeconds: 600);

        Assert.True(status == ScenarioStatus.Succeeded, run.Failure + " | " + Trace(rig));
        Assert.DoesNotContain(rig.Events, e => e.StartsWith("use:" + Corpse.ToString("X8"), StringComparison.Ordinal) || e.StartsWith("open:", StringComparison.Ordinal) || e.StartsWith("pick-up:", StringComparison.Ordinal));
        Assert.Single(rig.R.H.Log.Lines, l => l.Contains("loot: no walk to any corpse in this step", StringComparison.Ordinal));
    }

    [Fact]
    public void With_loot_off_a_kill_leaves_its_corpse_alone()
    {
        var rig = Rig();
        rig.Creature(Reaver, ReaverName, 4f);
        var run = new Probe(Context(rig, false));

        var (_, status) = rig.Run(run, maxSeconds: 600);

        Assert.True(status == ScenarioStatus.Succeeded, run.Failure + " | " + Trace(rig));
        Assert.DoesNotContain(rig.Events, e => e.StartsWith("pick-up:", StringComparison.Ordinal) || e.StartsWith("use:" + Corpse.ToString("X8"), StringComparison.Ordinal));
    }
}
