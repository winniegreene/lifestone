using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.Tests.Session.Quartermaster;
using Lifestone.Data.Animation;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Terrain;
using Lifestone.Data.Tests;
using Lifestone.Data.World;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.ServerTools;

namespace Lifestone.Client.Tests.Session.Journey;

public sealed class BlueAetheriaTests
{
    private const uint Aligned = 0x80000101, Tool = 0x80000102;
    private readonly QuestRig _rig = new(level: 94) { RecallTo = (QuestRig.HomeCell, new(84, 7.7f, 94)) };
    private readonly HashSet<string> _flags = [];
    private int _seen;
    private UpperLevelReturn? _remaining;

    private QuestRun Run(Action? extra = null, bool loot = false, UpperLevelReturn? landing = null)
    {
        var context = _rig.Context();
        context.Facts.UpperReturn = landing;
        if (loot) context.Facts.KillLoot = LootRules.Default;
        var run = new QuestRun(context, QuestCatalog.Get(MageMilestones.Blue), JourneyPlans.FromHome, null);
        _rig.Run(run, pump: () =>
        {
            extra?.Invoke();
            var requests = _rig.R.H.Net.ToolRequests();
            for (; _seen < requests.Count; _seen++)
            {
                if (!ToolsWire.TryParseRequest(requests[_seen]!["@lifestone ".Length..], out var request, out _) ||
                    request is not QuestRequest quest) continue;
                Assert.Equal(QuestAction.Has, quest.Action);
                var held = _flags.Contains(quest.Name);
                var data = new QuestData("has", quest.Name, held, held ? 1 : 0, held, held ? 1 : 0);
                _rig.R.H.ServerMessage(ToolsWire.Reply(ToolReply.Success(quest.Id, ToolVerbs.Quest, data), data.Describe()));
            }
        });
        _remaining = context.Facts.UpperReturn;
        return run;
    }

    private sealed class ClosedRoom : IShotCheck
    {
        public bool ClearAttackLine(in CellFrame from, in CellFrame to) => false;
        public ShotVerdict Check(IGameSessionView session, uint spellId, uint target) => throw new InvalidOperationException();
    }

    [Fact]
    public void A_field_skirmish_uses_room_walls_even_without_a_hunting_walker()
    {
        const uint guard = 0x8000839F;
        _rig.Put(QuestRun.BlueFields[1].Cell, new(80, -40, 24));
        _rig.Creature(guard, "Shivering Crystalline Wisp", 36, 42670);
        Assert.True(AutopilotVitalsGuard.ClearSkirmishLine(_rig.Session, guard));
        _rig.R.Api.UseShots(new ClosedRoom());
        Assert.False(AutopilotVitalsGuard.ClearSkirmishLine(_rig.Session, guard));
        Assert.True(AutopilotVitalsGuard.ClearSkirmishLine(_rig.Session, guard + 1));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_second_direct_return_requires_progress_since_the_first(bool progress)
    {
        _rig.Armed(2645, 48);
        _rig.PackItem(Aligned, MageMilestones.Aligned, "Aligned Mana Stone");
        _rig.Put(QuestRun.BlueEntrance, new(50, 0, 23.512f));
        var player = _rig.R.H.State.Self;
        var landing = new UpperLevelReturn(player, player.Guid, player.TeleportAnnouncements);
        _rig.Teleport(QuestRig.HomeCell, new(84, 7.7f, 94));
        _flags.Add(QuestRun.BlueFields[0].Stamp);
        _rig.OnUse[Aligned] = () => { if (progress) _flags.Add(QuestRun.BlueFields[1].Stamp); };
        var sent = false;
        var run = Run(() =>
        {
            if (sent || !_rig.R.H.Net.Sends.Any(s => s.Kind == FakeSendKind.CastUntargetedSpell && s.Guid == 2645)) return;
            sent = true;
            _rig.After(0.5, () =>
            {
                _rig.Teleport(QuestRun.BlueEntrance, new(50, 0, 23.512f));
                _rig.R.UseDone();
            });
        }, landing: landing);
        Assert.True(sent);
        Assert.Equal("blue:uncredited", run.FailName);
        Assert.Equal(progress, _remaining?.Inside(player) == true);
        _rig.Teleport(QuestRig.HomeCell, new(84, 7.7f, 94));
        Assert.False(_remaining?.Home(player) == true); // still in portal space
        _rig.R.Tick(1.1);
        _rig.Pump();
        Assert.Equal(progress, _remaining?.Home(player) == true);
        _rig.Teleport(0x00070143, new(50, 0, 20));
        _rig.R.Tick(1.1);
        _rig.Pump();
        _rig.Teleport(QuestRig.HomeCell, new(84, 7.7f, 94));
        _rig.R.Tick(1.1);
        _rig.Pump();
        Assert.False(_remaining?.Home(player) == true);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Only_a_direct_upper_level_return_uses_the_untied_recall(bool direct)
    {
        _rig.Armed(2645, 48);
        _rig.PackItem(Aligned, MageMilestones.Aligned, "Aligned Mana Stone");
        _rig.Put(QuestRun.BlueEntrance, new(50, 0, 23.512f));
        var player = _rig.R.H.State.Self;
        var landing = new UpperLevelReturn(player, player.Guid, player.TeleportAnnouncements);
        Assert.True(landing.Inside(player));
        Assert.False(landing.Home(player));
        if (!direct) _rig.Teleport(0x00070143, new(50, 0, 20));
        _rig.Teleport(QuestRig.HomeCell, new(84, 7.7f, 94));
        foreach (var field in QuestRun.BlueFields) _flags.Add(field.Stamp);
        var recalls = 0;
        var seen = 0;
        void AnswerRecall()
        {
            var sends = _rig.R.H.Net.Sends;
            while (seen < sends.Count)
            {
                var send = sends[seen++];
                if (send.Kind != FakeSendKind.CastUntargetedSpell) continue;
                Assert.Equal(2645u, (uint)send.Guid);
                recalls++;
                _rig.After(0.5, () =>
                {
                    _rig.Teleport(QuestRun.BlueEntrance, new(50, 0, 23.512f));
                    _rig.R.UseDone();
                });
            }
        }
        _rig.Travel.Refuse = request => request.Destination.Location.Position.CellId == QuestRun.BlueCenter.Cell ? null : "walk instead";
        _rig.OnUse[Aligned] = () =>
        {
            _flags.Add(QuestRun.BlueCenter.Stamp);
            _rig.R.PrivateInt(322, 1);
            _rig.PackItem(Tool, MageMilestones.Reveal, "Aetheria Mana Stone");
        };
        var run = Run(AnswerRecall, landing: landing);
        Assert.True(recalls == (direct ? 1 : 0), run.VerdictFields() + string.Join('\n', _rig.R.H.Log.Lines.TakeLast(9)));
        Assert.Equal(direct, run.QuestDone);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Portal_contact_while_walking_to_a_kill_requires_the_expected_destination(bool correct)
    {
        const uint attacker = 0x80001950, corpse = 0x80001951;
        _rig.Armed([.. ArenaProfile.LineNamed(ArenaProfile.WarLineName)!.Spells.Select(b => (ushort)b.Id)]);
        _rig.PackItem(Aligned, MageMilestones.Aligned, "Aligned Mana Stone");
        _rig.Put(0x2545002E, new(128.639f, 127.129f, 0.005f));
        foreach (var field in QuestRun.BlueFields) _flags.Add(field.Stamp);
        var attacked = false;
        _rig.Travel.RunningSteps = request =>
        {
            if (attacked || request.Destination.Location.Position.CellId != 0x2545002E) return 0;
            attacked = true;
            _rig.Attacker(attacker, "Jungle Reaver", 5);
            return int.MaxValue;
        };
        _rig.CastAt = (_, target) =>
        {
            _rig.Kill(target);
            _rig.Corpse(corpse, "Jungle Reaver", 5);
        };
        var entered = false;
        _rig.Travel.TakenOnContact = request =>
        {
            if (request.ObjectGuid != corpse) return false;
            entered = true;
            _rig.Teleport(correct ? QuestRun.BlueEntrance : QuestRig.HomeCell, new(50, 0, 23.512f));
            return true;
        };
        _rig.OnUse[Aligned] = () =>
        {
            _flags.Add(QuestRun.BlueCenter.Stamp);
            _rig.R.PrivateInt(322, 1);
            _rig.PackItem(Tool, MageMilestones.Reveal, "Aetheria Mana Stone");
        };
        var run = Run(loot: true);
        Assert.True(entered, run.VerdictFields() + string.Join('\n', _rig.R.H.Log.Lines.TakeLast(12)));
        Assert.DoesNotContain($"use:{corpse:X8}", _rig.Events);
        if (correct) Assert.True(run.QuestDone, run.VerdictFields());
        else Assert.Equal("walk:moved-in-the-fight", run.FailName);
    }

    [Theory]
    [InlineData(1, 2, true, false)]  // Confirmed Use, blocked walk, then a clean second use.
    [InlineData(2, 2, false, false)] // Repeated obstruction must stop.
    [InlineData(1, 1, true, false)]  // The teleport was already on its way.
    [InlineData(0, 1, false, false)] // A silent portal without a movement stall.
    [InlineData(1, 1, true, true)]   // Walking closer takes the portal on contact.
    public void Upper_portal_only_retries_a_new_stalled_walk(int stalls, int expectedUses, bool lands, bool contact)
    {
        const uint portal = 0x7254500E;
        var body = new StuckMoveBody { Stuck = 1 };
        _rig.R.H.Api.Move.Bind(body, runByDefault: false);
        _rig.PackItem(Aligned, MageMilestones.Aligned, "Aligned Mana Stone");
        _rig.Put(0x2545002E, new(128.639f, 127.129f, 0.005f));
        _rig.Npc(portal, "Empyrean Facility Upper Level", 42711, 0x2545002E, new(130.006f, 129.677f, -0.063f));
        foreach (var f in QuestRun.BlueFields) _flags.Add(f.Stamp);
        var uses = 0;
        void Land() => _rig.Teleport(QuestRun.BlueEntrance, new(50, 0, 23.512f));
        _rig.Travel.TakenOnContact = request =>
        {
            if (!contact || uses == 0 || request.Destination.Location.Position.CellId != 0x2545002E) return false;
            Assert.True(request.Range < 1);
            Land();
            return true;
        };
        void UsePortal()
        {
            if (++uses <= stalls) body.Stuck++;
            if (lands && !contact && uses == expectedUses) _rig.After(0.5, Land);
        }
        // Simulate both event orders. The live blocked walk was cancelled just
        // before UseDone, whereas the rig's normal OnUse runs after UseDone.
        if (contact) _rig.OnOpen[portal] = () => { UsePortal(); _rig.R.UseDone(); };
        else _rig.OnUse[portal] = UsePortal;
        _rig.OnUse[Aligned] = () =>
        {
            _flags.Add(QuestRun.BlueCenter.Stamp);
            _rig.R.PrivateInt(322, 1);
            _rig.PackItem(Tool, MageMilestones.Reveal, "Aetheria Mana Stone");
        };
        var run = Run();
        Assert.Equal(expectedUses, uses);
        if (lands) Assert.True(run.QuestDone, run.VerdictFields() + string.Join('\n', _rig.R.H.Log.Lines.TakeLast(12)));
        else Assert.Equal("blue:portal", run.FailName);
    }

    [Fact]
    public void A_Gotrok_covering_the_west_bend_does_not_end_the_quest_or_skip_the_portal()
    {
        _rig.PackItem(Aligned, MageMilestones.Aligned, "Aligned Mana Stone");
        _rig.Put(0x2E43000C, new(33, 80, 7.5f));
        foreach (var f in QuestRun.BlueFields) _flags.Add(f.Stamp);
        var blocked = 0;
        var passedRidge = false;
        var portal = 0;
        _rig.Travel.Refuse = request =>
        {
            var cell = request.Destination.Location.Position.CellId;
            if (cell == 0x24430036)
            {
                blocked++;
                return "travel:run:blocked: plan 2 rung 0: no path: goal-scarred (creature walls: 1: 0x800022EB 25.8 m)";
            }
            if (cell == 0x2444002E) passedRidge = true;
            if (cell == 0x2545002E)
            {
                portal++;
                return "travel:run:blocked: no path: goal-scarred";
            }
            return null;
        };
        var run = Run();
        Assert.Equal(1, blocked);
        Assert.True(passedRidge);
        Assert.Equal(2, portal); // The actual portal remains mandatory, with normal step-away recovery.
        Assert.False(run.QuestDone);
        Assert.DoesNotContain(QuestRun.BlueCenter.Stamp, _flags);
    }

    [Fact]
    public void A_restart_after_three_fields_visits_only_the_last_direction_and_center()
    {
        _rig.PackItem(Aligned, MageMilestones.Aligned, "Aligned Mana Stone");
        _rig.Put(QuestRun.BlueEntrance, new(50, 0, 23.512f));
        foreach (var f in QuestRun.BlueFields.Take(3)) _flags.Add(f.Stamp);
        var uses = 0;
        _rig.OnUse[Aligned] = () =>
        {
            var expected = uses++ == 0 ? QuestRun.BlueFields[^1] : QuestRun.BlueCenter;
            Assert.Equal(expected.Cell, _rig.R.H.State.Self.Position!.Value.CellId);
            _flags.Add(expected.Stamp);
            if (expected == QuestRun.BlueCenter)
            {
                _rig.R.PrivateInt(322, 1);
                _rig.PackItem(Tool, MageMilestones.Reveal, "Aetheria Mana Stone");
            }
        };
        var run = Run();
        Assert.True(run.QuestDone, run.VerdictFields() + string.Join('\n', _rig.R.H.Log.Lines.TakeLast(12)));
        Assert.Equal(2, uses);
        Assert.Equal(5, _flags.Count);
    }

    [Fact]
    public void The_center_waits_for_the_slot_and_delayed_tool_before_using_the_stone_again()
    {
        _rig.PackItem(Aligned, MageMilestones.Aligned, "Aligned Mana Stone");
        _rig.Put(QuestRun.BlueEntrance, new(50, 0, 23.512f));
        foreach (var f in QuestRun.BlueFields) _flags.Add(f.Stamp);
        var ticks = 0;
        var uses = 0;
        _rig.OnUse[Aligned] = () => uses++;
        var run = Run(() =>
        {
            if (uses == 0) return;
            // The rig's clock advances in quarter seconds.
            if (++ticks == 18)
            {
                _flags.Add(QuestRun.BlueCenter.Stamp);
                _rig.R.PrivateInt(322, 1);
            }
            if (ticks == 30) _rig.PackItem(Tool, MageMilestones.Reveal, "Aetheria Mana Stone");
        });
        Assert.True(run.QuestDone, run.VerdictFields());
        Assert.Equal(1, uses);
    }

    [Fact]
    public void The_wisp_approach_uses_the_same_health_check_before_the_portal()
    {
        _rig.PackItem(Aligned, MageMilestones.Aligned, "Aligned Mana Stone");
        _rig.Put(0x2545002E, new(128.639f, 127.129f, 0.005f));
        _rig.Caster.SetHealth(100);
        Assert.Equal("blue:health", Run().FailName);
        Assert.DoesNotContain($"use:{Aligned:X8}", _rig.Events);
    }

    [Fact]
    public void A_low_health_mage_without_a_heal_stays_out_of_the_next_group()
    {
        _rig.PackItem(Aligned, MageMilestones.Aligned, "Aligned Mana Stone");
        _rig.Put(QuestRun.BlueEntrance, new(50, 0, 23.512f));
        _flags.Add(QuestRun.BlueFields[0].Stamp);
        _rig.Caster.SetHealth(100);
        Assert.Equal("blue:health", Run().FailName);
        Assert.DoesNotContain($"use:{Aligned:X8}", _rig.Events);
    }

    [Fact]
    public void Fighting_three_other_wisps_does_not_use_up_the_fourth_wisps_decision_window()
    {
        var windows = new Skirmish.FirstCastWindows();
        const uint first = 0x80007D78;
        windows.Focus(first, 0);
        windows.Focus(2, 3);
        windows.Cast(2);
        windows.Focus(3, 14);
        windows.Focus(4, 30);
        Assert.Equal((3d, false), windows.Focus(first, 41));
        Assert.True(windows.Focus(first, 49).Seconds > Skirmish.FightBackDecisionSeconds);
        windows.Leave(first);
        Assert.True(windows.Focus(2, 50).Cast);
        Assert.Equal((0d, false), windows.Focus(first, 54));
    }

    [Fact]
    public void A_wisp_arriving_while_the_field_settles_is_killed_before_the_stone_is_used()
    {
        const uint guard = 0x80007D78;
        _rig.Armed([.. ArenaProfile.LineNamed(ArenaProfile.WarLineName)!.Spells.Select(b => (ushort)b.Id)]);
        _rig.PackItem(Aligned, MageMilestones.Aligned, "Aligned Mana Stone");
        var north = QuestRun.BlueFields[0];
        _rig.Put(north.Cell, north.Place.Point!.Value);
        foreach (var other in QuestRun.BlueFields.Skip(1)) _flags.Add(other.Stamp);
        var killed = false;
        _rig.CastAt = (_, target) =>
        {
            Assert.Equal(guard, target);
            _rig.Kill(guard);
            killed = true;
        };
        _rig.OnUse[Aligned] = () =>
        {
            Assert.True(killed);
            if (_flags.Add(north.Stamp)) return;
            _flags.Add(QuestRun.BlueCenter.Stamp);
            _rig.R.PrivateInt(322, 1);
            _rig.PackItem(Tool, MageMilestones.Reveal, "Aetheria Mana Stone");
        };
        var frames = 0;
        var run = Run(() =>
        {
            if (_seen >= 5 && ++frames == 3) _rig.Creature(guard, "Shivering Crystalline Wisp", 2, 42670);
        });
        Assert.True(run.QuestDone, run.VerdictFields() + string.Join('\n', _rig.R.H.Log.Lines.TakeLast(12)));
        Assert.True(killed);
    }

    [Fact]
    public void An_uncredited_field_cannot_advance_the_route()
    {
        _rig.PackItem(Aligned, MageMilestones.Aligned, "Aligned Mana Stone");
        _rig.Put(QuestRun.BlueEntrance, new(50, 0, 23.512f));
        Assert.False(Run().QuestDone);
        Assert.Equal(2, _rig.Events.Count(e => e == $"use:{Aligned:X8}"));
        Assert.Empty(_flags);
    }

    [Fact]
    public void A_blocked_bridge_cannot_open_the_first_door_or_charge_the_field()
    {
        _rig.PackItem(Aligned, MageMilestones.Aligned, "Aligned Mana Stone");
        _rig.Put(QuestRun.BlueEntrance, new(50, 0, 23.512f));
        var stops = new List<uint>();
        _rig.Travel.Refuse = request =>
        {
            stops.Add(request.Destination.Location.Position.CellId);
            return "bridge blocked";
        };
        Assert.False(Run().QuestDone);
        Assert.Contains(QuestRun.NorthBridge.Cell, stops);
        Assert.DoesNotContain(QuestRun.BlueFields[0].Cell, stops);
        Assert.DoesNotContain($"use:{Aligned:X8}", _rig.Events);
    }

    [Fact]
    public void An_unconfirmed_reveal_never_spends_a_second_item_or_replays_the_facility()
    {
        _rig.R.PrivateInt(322, 1);
        _flags.Add(QuestRun.BlueCenter.Stamp);
        _rig.PackItem(Tool, MageMilestones.Reveal, "Aetheria Mana Stone");
        _rig.PackItem(0x800009B2, MageMilestones.BlueSigil, "Coalesced Aetheria");
        _rig.PackItem(0x800009C0, MageMilestones.BlueSigil, "Coalesced Aetheria");
        var uses = 0;
        _rig.OnRecipe = (source, _) => { Assert.Equal(Tool, source); uses++; _rig.R.UseDone(); };
        var run = Run();
        Assert.False(run.QuestDone);
        Assert.Equal(1, uses);
        Assert.Equal(QuestRig.HomeCell, _rig.R.H.State.Self.Position!.Value.CellId);
    }

    [Fact]
    public void Two_drops_are_revealed_in_place_and_the_better_one_is_worn()
    {
        const uint first = 0x800009B2, second = 0x800009C0;
        _rig.R.PrivateInt(322, 1);
        _flags.Add(QuestRun.BlueCenter.Stamp);
        _rig.PackItem(Tool, MageMilestones.Reveal, "Aetheria Mana Stone");
        _rig.PackItem(first, MageMilestones.BlueSigil, "Coalesced Aetheria");
        _rig.PackItem(second, MageMilestones.BlueSigil, "Coalesced Aetheria");
        var r = _rig.R;
        var revealed = new HashSet<uint>();
        _rig.OnRecipe = (source, target) =>
        {
            Assert.Equal(Tool, source);
            Assert.True(revealed.Add(target));
            var basis = ReducerHarness.Create(target, ReducerHarness.Stamps(), null, name: "Aetheria");
            r.H.R.Reducer.OnCreateObject(r.H.R.Context, basis with { Weenie = basis.Weenie with {
                Name = "Aetheria", WeenieClassId = MageMilestones.BlueSigil, ItemType = 0x800,
                Header = WeenieHeaderFlags.ValidLocations | WeenieHeaderFlags.Container, ContainerId = WorldActionRig.Player,
                ValidLocations = GrowingEquipment.BlueSlot,
            } }, isUpdate: true);
            r.UseDone();
        };
        var n = 0;
        uint sequence = 1000;
        var run = Run(() =>
        {
            while (n < r.H.Net.Sends.Count)
            {
                var s = r.H.Net.Sends[n++];
                if (s.Kind == FakeSendKind.Identify)
                {
                    var best = s.Guid == second;
                    var report = GrowingEquipmentTests.Read(s.Guid, best ? 35 : 37, 2, proc: best ? 5206u : 5205u);
                    r.H.R.Reducer.OnIdentifyResponse(r.H.R.Context, new GameEventHeader(WorldActionRig.Player, sequence++, 0x00C9), report);
                }
                if (s.Kind == FakeSendKind.GetAndWieldItem)
                {
                    Assert.Equal(second, s.Guid);
                    r.H.R.Reducer.OnWieldObject(r.H.R.Context, new GameEventHeader(WorldActionRig.Player, sequence++, GameEventTypes.WieldObject),
                        new WieldObjectEvent(s.Guid, GrowingEquipment.BlueSlot));
                }
            }
        });
        Assert.True(run.QuestDone, run.VerdictFields() + string.Join('\n', r.H.Log.Lines.TakeLast(10)));
        Assert.Equal(2, revealed.Count);
        Assert.Contains(r.H.State.Self.Inventory.Equipped, e => e.Guid == second && e.Location == GrowingEquipment.BlueSlot);
        Assert.True(r.H.State.Self.Inventory.Find(Tool).Held);
    }

    [Fact]
    public void The_center_stamp_alone_is_not_the_blue_slot()
    {
        _flags.Add(QuestRun.BlueCenter.Stamp);
        Assert.Equal("blue:slot-mismatch", Run().FailName);
    }

    [Theory]
    [InlineData(MageMilestones.Blue, 75)]
    [InlineData(MageMilestones.Oswald, 90)]
    [InlineData(MageMilestones.Bellas, 125)]
    public void Trials_require_commands_and_keep_their_materials(string key, int level)
    {
        var quest = QuestCatalog.Get(key);
        Assert.Equal(level, quest.Level!.Min);
        Assert.Equal(AutopilotQuestUse.Command, AutopilotSettingsFile.Sprint().QuestUseAt(key, level));
        var materials = QuestMaterials.Of([quest]);
        foreach (var wcid in MageMilestones.Materials(key))
        {
            Assert.Contains(wcid, ResupplyRun.QuestItemWcids);
            Assert.Equal(key, materials.QuestOf(wcid));
        }
        Assert.Contains(MageMilestones.ManaForgeKey, ResupplyRun.QuestItemWcids);
    }
}

public sealed partial class TownNetworkWalkDatTests
{
    [RequiresDatsFact]
    public void BlueRoute_the_portal_platform_reaches_the_north_field()
    {
        var landing = new CellFrame(QuestRun.BlueEntrance, new AcFrame(new(50, 0, 23.5124f), Quaternion.Identity));
        using var rig = Rig(landing);
        var field = QuestRun.BlueFields[0].Place;
        var walk = Walk(rig, landing, rig.PointGoal(field.Cell, field.Point!.Value));
        Assert.True(walk.Ok, walk.Why);
    }
}

public sealed class BlueRouteTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    [Fact]
    public void A_corridor_leading_away_from_the_portal_counts_as_progress_but_a_real_stall_still_stops()
    {
        static CellFrame At(float x, float y, float z = 30) =>
            new(0x02AA0212, new AcFrame(new(x, y, z), Quaternion.Identity));
        var start = At(100, -421);
        var here = At(16, -440);
        var goal = new Lifestone.Client.World.CellPosition(0x02AA0212, new(300, -30, 0));
        var path = new NavPath(NavPathStatus.Found,
            [new(start, false), new(At(10, -441), false), new(At(10, -30), false), new(At(300, -30, 0), false)], null, []);
        var first = GuardedWalkStops.LeftInRooms(path, start, goal);
        var now = GuardedWalkStops.LeftInRooms(path, here, goal);
        Assert.True(first - now > 80);
        var stops = Enumerable.Repeat(new WalkStop(443, 1, 1, first), 6).ToArray();
        Assert.True(WalkStops.Judge(stops, 499, 3).Retreat);
        Assert.False(WalkStops.Judge(stops, 499, 3, now).Retreat);
        Assert.True(WalkStops.Judge(stops, 443, 3, first).Retreat);
        Assert.Null(GuardedWalkStops.LeftInRooms(path, At(16, -440, 50), goal));
        Assert.Null(GuardedWalkStops.LeftInRooms(path, here, new(goal.CellId, new(80, -40, 30))));
        Assert.Null(GuardedWalkStops.LeftInRooms(null, here, goal));
    }

    [RequiresDatsFact]
    public void The_upper_floor_connects_all_directions_then_center()
    {
        var start = QuestRun.BlueEntrance;
        var point = new Vector3(50, 0, 23.5124f);
        var bridge = QuestRun.NorthBridge;
        var approach = Walk(start, point, bridge, new NavMap());
        Assert.All(approach.Waypoints, p => Assert.True(p.At.Origin.Y > -9, p.At.Origin.ToString()));
        start = bridge.Cell;
        point = bridge.Point!.Value;
        foreach (var f in QuestRun.BlueFields.Append(QuestRun.BlueCenter))
        {
            Walk(start, point, f.Place, new NavMap());
            start = f.Cell;
            point = f.Place.Point!.Value;
        }
    }

    [RequiresDatsFact]
    public void Desert_March_reaches_Obsidian_Rim()
    {
        var goal = new QuestPlace(0x02AA014D, new(300, -30, 0.005f), "Obsidian Rim");
        var path = Walk(0x02AA022F, new(50, -500, 30), goal, new NavMap());
        var end = new Lifestone.Client.World.CellPosition(goal.Cell, goal.Point!.Value);
        var distance = GuardedWalkStops.LeftInRooms(path, path.Waypoints[0].At, end);
        Assert.True(distance > 600, $"Expected the full corridor, got {distance} m");
        Assert.Equal(0, GuardedWalkStops.LeftInRooms(path, path.Waypoints[^1].At, end));
    }

    [RequiresDatsFact]
    public void The_southern_pass_reaches_the_portal_with_a_limited_map() => SouthernPass(false);

    [RequiresDatsFact]
    public void The_southern_pass_avoids_a_Gotrok_covering_the_old_bend() => SouthernPass(true);

    private void SouthernPass(bool blocked)
    {
        var start = 0x2E43000Cu;
        var origin = new Vector3(33, 80, 7.5f);
        var retreat = new NavPoint(0x27430000, new(82.22f, 108.98f, 0)).Global;
        var scars = new NavScars();
        // The stalled walk was 79 m east of the creature. Its 25.8 m wall
        // included the old goal. Reproduce that geometry without a live spawn.
        if (blocked) scars.Add(new NavPoint(0x27430000, new(60.5f, 23.5f, 0)), 25.8f, TimeSpan.FromHours(1));
        var collision = new LandblockCollisionBuilder(fixture.Dats);
        foreach (var stop in QuestRun.RimApproach.Append(new QuestPlace(0x2545002E, new(130.006f, 129.677f, -0.063f), "Upper Level")))
        {
            var map = new NavMap();
            var a = LandblockCoord.FromId(start);
            var b = LandblockCoord.FromId(stop.Cell);
            for (var x = Math.Min((int)a.X, b.X); x <= Math.Max((int)a.X, b.X); x++)
            for (var y = Math.Min((int)a.Y, b.Y); y <= Math.Max((int)a.Y, b.Y); y++)
                map.Attach(NavTileBuilder.Build(collision.Build(new LandblockCoord((byte)x, (byte)y))));
            var previous = new NavPoint(start, origin).Global;
            Assert.True(map.TryGetNode(new NavPoint(stop.Cell & 0xFFFF0000u, stop.Point!.Value), out var node));
            Assert.True(Math.Abs(node.Z - stop.Point.Value.Z) < 2, $"{stop.Name} elevation {node.Z}");
            foreach (var point in Walk(start, origin, stop, map, scars).Waypoints)
            {
                // Test each segment, including long shortcuts across landblock boundaries.
                var next = new NavPoint(point.At.CellId, point.At.Origin).Global;
                var leg = next - previous;
                var t = leg.LengthSquared() == 0 ? 0 : Math.Clamp(Vector2.Dot(retreat - previous, leg) / leg.LengthSquared(), 0, 1);
                Assert.True(Vector2.Distance(previous + t * leg, retreat) >= 60, stop.Name);
                previous = next;
            }
            start = stop.Cell;
            origin = stop.Point!.Value;
        }
    }

    [RequiresDatsFact]
    public void The_west_ridge_remains_reachable_from_the_stop_when_a_Gotrok_covers_the_bend()
    {
        var map = new NavMap();
        var collision = new LandblockCollisionBuilder(fixture.Dats);
        foreach (var x in new byte[] { 0x24, 0x25 })
        foreach (var y in new byte[] { 0x43, 0x44 })
            map.Attach(NavTileBuilder.Build(collision.Build(new LandblockCoord(x, y))));
        var scars = new NavScars();
        var bend = QuestRun.RimApproach[^2];
        var covered = new NavPoint(bend.Cell & 0xFFFF0000u, bend.Point!.Value);
        scars.Add(covered, 25.8f, TimeSpan.FromHours(1));
        var origin = new Vector3(23.5f, 100.87f, 0);
        var previous = new NavPoint(0x25430000, origin).Global;
        foreach (var point in Walk(0x25430005, origin, QuestRun.RimApproach[^1], map, scars).Waypoints)
        {
            var next = new NavPoint(point.At.CellId, point.At.Origin).Global;
            var leg = next - previous;
            var t = leg.LengthSquared() == 0 ? 0 : Math.Clamp(Vector2.Dot(covered.Global - previous, leg) / leg.LengthSquared(), 0, 1);
            Assert.True(Vector2.Distance(previous + t * leg, covered.Global) >= 25.8f);
            previous = next;
        }
    }

    [RequiresDatsFact]
    public void The_Xarabydun_landing_reaches_Cypher()
    {
        var map = new NavMap();
        map.Attach(NavTileBuilder.Build(new LandblockCollisionBuilder(fixture.Dats).Build(new LandblockCoord(0x93, 0x4B))));
        Walk(0x934B0021, new(108.3f, 6.1f, 18.1f), new(0x934B012E, new(35.5683f, 28.648f, 17.205f), "Cypher"), map);
    }

    private NavPath Walk(uint cell, Vector3 origin, QuestPlace spot, NavMap map, NavScars? scars = null)
    {
        var planner = new JourneyLegPlanner(fixture.Dats);
        var start = new CellFrame(cell, new AcFrame(origin, Quaternion.Identity));
        var goal = NavGoal.ToPoint(new NavPoint(spot.Cell & 0xFFFF0000u, spot.Point!.Value), LandDefs.IsOutdoorCell(spot.Cell) ? null : spot.Cell);
        var source = planner.SourceFor(cell, spot.Cell, map);
        if (cell >> 16 == QuestRun.BlueEntrance >> 16)
            Assert.NotNull(planner.GiveDungeonLegs(source, cell, spot.Cell, () => (200, 200), NullLogSink.Instance, "blue-test"));
        if (cell == QuestRun.BlueEntrance)
            Assert.Null(Assert.IsType<IndoorOutdoorPathSource>(source).Rooms.LegSource);
        var path = source.Plan(start, goal, scars ?? new NavScars());
        Assert.True(path.Status == NavPathStatus.Found, $"Walk to {spot.Name}: {path.Status} {path.Reason}");
        Assert.InRange(Vector3.Distance(path.Waypoints[^1].At.Origin, spot.Point!.Value), 0, 4);
        return path;
    }
}
