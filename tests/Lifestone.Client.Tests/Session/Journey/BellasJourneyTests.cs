using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Animation;
using Lifestone.Data.Physics.Geometry;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Terrain;
using Lifestone.Data.Tests;
using Lifestone.Data.World;
using Lifestone.Net.Types;
using Lifestone.ServerTools;
using static Lifestone.Client.Session.Quests.BellasAugmentation;

namespace Lifestone.Client.Tests.Session.Journey;

public sealed class BellasJourneyTests(DatSetFixture dats) : IClassFixture<DatSetFixture>
{
    private static readonly Vector3 Home = new(84, 7.7f, 94);
    private readonly Dictionary<string, int> _stamps = [];
    private int _seen;
    private bool _unread;

    private void Pump(QuestRig rig)
    {
        var requests = rig.R.H.Net.ToolRequests();
        for (; _seen < requests.Count; _seen++)
        {
            if (!ToolsWire.TryParseRequest(requests[_seen]!["@lifestone ".Length..], out var request, out _) ||
                request is not QuestRequest quest) continue;
            Assert.Equal(QuestAction.Has, quest.Action);
            var held = _stamps.TryGetValue(quest.Name, out var solves);
            var data = new QuestData("has", quest.Name, held, solves, held, solves);
            var reply = _unread
                ? ToolReply.Failure(quest.Id, ToolVerbs.Quest, new ToolError(ToolErrors.NotInWorld, "offline"))
                : ToolReply.Success(quest.Id, ToolVerbs.Quest, data);
            rig.R.H.ServerMessage(ToolsWire.Reply(reply, data.Describe()));
        }
    }

    private QuestRun Run(QuestRig rig, JourneyContext context, Action? extra = null)
    {
        var run = new QuestRun(context, QuestCatalog.Get(Key), JourneyPlans.FromHome, null);
        rig.Run(run, pump: () =>
        {
            extra?.Invoke();
            Pump(rig);
        });
        return run;
    }

    [Fact]
    public void Quest_requires_an_explicit_command_and_level_125()
    {
        var quest = QuestCatalog.Get(Key);
        Assert.Null(quest.Ladder);
        Assert.Equal(MinLevel, quest.Level!.Min);
        Assert.Equal(CooldownSeconds, quest.TimerSeconds);
        Assert.Equal(GemStamp, quest.Done.Stamp);

        var rig = new QuestRig(124);
        Assert.Equal("bellas:level", Run(rig, rig.Context()).FailName);
        Assert.Empty(rig.Travel.Requests);
        Assert.Empty(rig.Events);
    }

    [Fact]
    public void Unread_stamps_leave_held_jaw_and_portals_alone()
    {
        _unread = true;
        var rig = new QuestRig(MinLevel);
        rig.PackItem(0x80001001, Jaw, JawItem.Name);
        Assert.Equal("bellas:stamp-unread", Run(rig, rig.Context()).FailName);
        Assert.Empty(rig.Travel.Requests);
        Assert.Empty(rig.Events);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Interrupted_pickup_reconciles_only_with_both_new_gem_and_new_solve(bool hasGem)
    {
        var rig = new QuestRig(MinLevel) { RecallTo = (QuestRig.HomeCell, Home) };
        var context = rig.Context();
        var original = new QuestTimers("Winnie");
        original.SetBellasPickup(new BellasAugmentation.Pickup(0, 1));
        var checkpoint = QuestTimers.Parse(original.ToJson(), "Winnie");
        context.QuestTimersInUse.SetBellasPickup(checkpoint.BellasPickup);
        _stamps[GemStamp] = 2;
        rig.Put(BellasRoom.Cell, BellasRoom.Point!.Value);
        if (hasGem) rig.PackItem(0x80001002, Gem, GemItem.Name);

        var run = Run(rig, context);
        Assert.Equal(hasGem, run.QuestDone);
        if (hasGem)
        {
            var timer = Assert.Single(context.QuestTimersInUse.Entries);
            Assert.Equal(TimeSpan.FromDays(6), timer.NextDue - timer.LastCompleted);
            Assert.Null(context.QuestTimersInUse.BellasPickup);
        }
        else
        {
            Assert.Equal("bellas:gem-missing", run.FailName);
            Assert.Empty(context.QuestTimersInUse.Entries);
            Assert.NotNull(context.QuestTimersInUse.BellasPickup);
        }
        Assert.Empty(rig.Events);
        Assert.Single(rig.Acts, a => a == "recall");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Retrying_before_pickup_uses_only_one_new_gem_and_preserves_older_blanks(bool cooldown)
    {
        var rig = new QuestRig(MinLevel) { RecallTo = (QuestRig.HomeCell, Home) };
        var context = rig.Context();
        const uint prior = 0x80001003, bellas = 0x80001004, corpse = 0x80001005, prize = 0x80001006;
        rig.PackItem(prior, Gem, GemItem.Name);
        context.QuestTimersInUse.SetBellasPickup(new BellasAugmentation.Pickup(1, 2));
        _stamps[GemStamp] = 2;
        _stamps[AccessStamp] = 1;
        rig.Put(BellasApproach.Cell, BellasApproach.Point!.Value);
        rig.Armed([.. ArenaProfile.LineNamed(ArenaProfile.WarLineName)!.Spells.Select(spell => (ushort)spell.Id)]);
        rig.Npc(bellas, BellasRoom.Name, BellasWcid, BellasApproach.Cell, BellasApproach.Point.Value + new Vector3(2, 0, 0), creature: true);
        rig.CastAt = (_, target) =>
        {
            Assert.Equal(bellas, target);
            rig.Kill(target);
            rig.Corpse(corpse, BellasRoom.Name, 2);
        };
        CorpseDrop(rig, corpse, prize, GemItem);
        if (cooldown) rig.RefusedPickUps.Add(prize);
        bool pickupAnswered = false;
        var run = Run(rig, context, () =>
        {
            if (pickupAnswered || !rig.Events.Contains($"pick-up:{prize:X8}")) return;
            pickupAnswered = true;
            if (cooldown) rig.System("You may complete this quest again in 3h 4m 5s.");
            else
            {
                _stamps[GemStamp] = 3;
                _stamps.Remove(AccessStamp);
            }
        });
        Assert.True(run.QuestDone == !cooldown, run.FailName + " " + string.Join(" ", rig.R.H.Log.Lines.TakeLast(12)));
        Assert.Equal(cooldown ? "bellas:gem-on-timer" : null, run.FailName);
        Assert.True(rig.R.H.State.Self.Inventory.Contains(prior));
        Assert.Equal(!cooldown, rig.R.H.State.Self.Inventory.Contains(prize));
        Assert.Single(rig.Events, e => e == $"pick-up:{prize:X8}");
        Assert.DoesNotContain(rig.Events, e => e.StartsWith("give:", StringComparison.Ordinal) || e == $"use:{prize:X8}");
        Assert.Null(context.QuestTimersInUse.BellasPickup);
        Assert.NotNull(context.QuestTimersInUse.Get(Key));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Only_a_new_access_attempt_uses_the_carried_jaw_and_a_missing_pickup_keeps_the_timer_clear(bool alreadyFlagged)
    {
        var rig = new QuestRig(MinLevel) { RecallTo = (QuestRig.HomeCell, Home) };
        var context = rig.Context();
        const uint jaw = 0x80001007;
        rig.PackItem(jaw, Jaw, JawItem.Name);
        if (alreadyFlagged) _stamps[AccessStamp] = 1;
        foreach (var portal in new[] { Network, Eastwatch, FiunOutpost, Upper, Lower, Main })
        {
            rig.Npc(portal.Wcid, portal.Origin.Name, portal.Wcid, portal.Origin.Cell, portal.Origin.Point!.Value);
            rig.OnUse[portal.Wcid] = () =>
            {
                if (portal == Upper) Assert.Equal(1, _stamps[AccessStamp]);
                rig.Teleport(portal.Drop, Vector3.Zero);
            };
        }
        rig.Npc(RehlyunWcid, RehlyunPlace.Name, RehlyunWcid, RehlyunPlace.Cell, RehlyunPlace.Point!.Value);
        rig.OnGive[RehlyunWcid] = item =>
        {
            Assert.Equal(jaw, item);
            rig.Removed(item);
            _stamps[AccessStamp] = 1;
        };
        rig.Armed([.. ArenaProfile.LineNamed(ArenaProfile.WarLineName)!.Spells.Select(spell => (ushort)spell.Id)]);
        var run = Run(rig, context);
        Assert.Equal("kill:nothing-to-kill", run.FailName);
        Assert.DoesNotContain(rig.Events, e => e == $"use:{Vault.Wcid:X8}");
        Assert.Equal(alreadyFlagged ? 0 : 1, rig.Events.Count(e => e == $"give:{jaw:X8}@{RehlyunWcid:X8}"));
        Assert.Equal(alreadyFlagged, rig.R.H.State.Self.Inventory.Contains(jaw));
        Assert.Single(rig.Travel.Requests, r => r.AuthoredCrossing == Ridge);
        Assert.Contains($"use:{Main.Wcid:X8}", rig.Events);
        Assert.Empty(context.QuestTimersInUse.Entries);
        Assert.NotNull(context.QuestTimersInUse.BellasPickup);
    }

    private static void CorpseDrop(QuestRig rig, uint corpse, uint prize, QuestThing drop)
    {
        rig.OnOpen[corpse] = () =>
        {
            rig.ChestOpens(corpse, prize);
            var item = ReducerHarness.Create(prize, ReducerHarness.Stamps(), null, name: drop.Name);
            rig.R.H.R.Reducer.OnCreateObject(rig.R.H.R.Context, item with
            {
                Weenie = item.Weenie with
                {
                    Name = drop.Name, Header = WeenieHeaderFlags.Container, ContainerId = corpse,
                    WeenieClassId = drop.Wcid!.Value, ItemType = 1
                }
            }, isUpdate: false);
        };
    }

    [RequiresDatsFact]
    public void The_production_planner_derives_vault_and_main_drops_and_walks_to_the_boss()
    {
        var planner = new JourneyLegPlanner(dats.Dats);
        foreach (var (cell, point, to, drops) in new (uint, Vector3, QuestPlace, int)[]
        {
            (Vault.Drop, new(70, -40, .005f), EaterRoom, 3),
            (Upper.Drop, new(30, -300, .005f), Lower.Origin, 0),
            (Lower.Drop, new(152.833f, -103.059f, 6.005f), LowerLanding, 2),
            (LowerLanding.Cell, LowerLanding.Point!.Value, RampFoot, 0),
            (RampTop.Cell, RampTop.Point!.Value, Main.Origin, 0),
            (Main.Drop, new(129.225f, -210.094f, -5.995f), MainLanding, 1),
            (MainLanding.Cell, MainLanding.Point!.Value, BellasApproach, 0),
            (0x007D01C4, new(24.208914f, -110.96312f, -11.995f), Main.Origin, 0)
        })
        {
            var source = planner.SourceFor(cell, to.Cell, new NavMap());
            Assert.NotNull(planner.GiveDungeonLegs(source, cell, to.Cell, () => (200, 200), NullLogSink.Instance, "bellas", to == LowerLanding ? [LowerDescent] : []));
            var start = new CellFrame(cell, new AcFrame(point, Quaternion.Identity));
            var goal = NavGoal.ToPoint(new NavPoint(to.Cell & 0xFFFF0000u, to.Point!.Value), to.Cell);
            var path = source.Plan(start, goal, new NavScars());
            Assert.True(path.Status == NavPathStatus.Found, $"{cell:X8} to {to.Name}: {path.Reason}");
            Assert.Equal(drops, path.Waypoints.Count(w => w.Leg is { Kind: PilotLegKind.Drop, Level: false }));
        }
    }

    [RequiresDatsTheory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(4)]
    public void A_body_walks_or_resumes_the_west_ramp_onto_the_bridge(int start)
    {
        using var rig = new FacilityHubWalkDatTests.Rig(dats.Dats, WestRamp[start]);
        var end = rig.Run(rig.PointGoal(RampTop.Cell, RampTop.Point!.Value), RampTop.Name, way: new AuthoredWaySource(WestRamp));
        Assert.True(end.Arrived, end.Line);
    }

    [RequiresDatsFact]
    public void The_supplemental_Lower_Level_drop_has_a_physical_landing()
    {
        var data = dats.Dats;
        var geometry = new PhysicsGeometryLibrary(data);
        var collision = new LandblockCollisionBuilder(data, geometry).Build(LandblockCoord.FromId(LowerDescent.FromCell));
        var proof = MapWayLegs.ProveFresh(data, geometry, new DatAnimationSource(data), collision, new OfflinePlayerWeenie(200, 200), LowerDescent);
        Assert.True(proof.Walked, proof.Why);
        Assert.Equal(LowerDescent.ToCell, proof.EndCell);
        Assert.InRange(Vector3.Distance(proof.End, LowerDescent.Landing), 0, .15f);
    }

    [RequiresDatsFact]
    public void The_Eastwatch_walk_joins_the_summit_by_the_verified_ridge()
    {
        var builder = new LandblockCollisionBuilder(dats.Dats);
        var map = new NavMap();
        for (var x = 0x41; x <= 0x4B; x++)
        for (var y = 0xEE; y <= 0xFB; y++)
            map.Attach(NavTileBuilder.Build(builder.Build(new LandblockCoord((byte)x, (byte)y))));

        var planner = new PathPlanner(map);
        var eastwatch = new NavPoint(Eastwatch.Drop & 0xFFFF0000u, new(70, 70, 170.005f));
        var takeoff = new NavPoint(Ridge.FromCell & 0xFFFF0000u, Ridge.Start);
        var landing = new NavPoint(Ridge.ToCell & 0xFFFF0000u, Ridge.Landing);
        var portal = new NavPoint(Upper.Origin.Cell & 0xFFFF0000u, Upper.Origin.Point!.Value);
        Assert.Equal(NavStatus.Found, planner.Plan(eastwatch, NavGoal.ToPoint(takeoff, null)).Status);
        Assert.Equal(NavStatus.Found, planner.Plan(landing, NavGoal.ToPoint(portal, null)).Status);
        Assert.Equal(NavStatus.Found, planner.Plan(eastwatch, NavGoal.ToPoint(new NavPoint(Vault.Origin.Cell & 0xFFFF0000u, Vault.Origin.Point!.Value), null)).Status);
    }

    [RequiresDatsTheory]
    [InlineData(103, 178)]
    [InlineData(200, 200)]
    public void The_authored_ridge_jump_plays_and_replans_from_the_landing(int runSkill, int jumpSkill)
    {
        var start = new CellFrame(Ridge.FromCell, new AcFrame(Ridge.Start, Quaternion.Identity));
        using var rig = new FacilityHubWalkDatTests.Rig(dats.Dats, start, runSkill: runSkill, jumpSkill: jumpSkill, steady: true);
        var goal = rig.PointGoal(Ridge.ToCell, Ridge.Landing);
        var landed = 0;
        var log = new RecordingLogSink();
        var result = rig.Run(goal, Ridge.Name, way: new AuthoredCrossingSource(Ridge),
            options: new NavRunnerOptions { Name = Ridge.Name, Pilot = rig.Pilot },
            measured: (runner, _) => landed = runner.LegsLanded, log: log);
        Assert.True(result.Arrived, result.Line + Environment.NewLine + string.Join(Environment.NewLine, log.Lines));
        Assert.Equal(Ridge.ToCell, rig.Position.CellId);
        Assert.Equal(1, landed);
    }
}
