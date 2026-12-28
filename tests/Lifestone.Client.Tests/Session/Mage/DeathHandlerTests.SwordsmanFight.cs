using System.Numerics;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.World;
using Lifestone.Data.Physics.World;
using Lifestone.Data.World;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>The trip to a swordsman's corpse with the fight it really has (<see cref="DeathScenario.DefaultFightLeg"/>): his own swings, over a script of the server's melee.</summary>
public sealed partial class DeathHandlerTests
{
    /// <summary>
    /// The death station as the autopilot starts it. He died in a pass of his own buffs, the wand in his hand: at the lifestone he takes weapon and shield, goes back on foot, walks up to the creature beside the corpse, kills it and
    /// takes his kit back. With <paramref name="fightsOn"/> the station's own fight follows, at one that comes when the trip is over.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void He_arms_himself_goes_back_and_swings_his_way_to_his_corpse(bool fightsOn)
    {
        const uint InTheWay = 0x80000777, Later = 0x80000778;
        const string Armed = "Academy Dirk + Round Shield";
        uint kit = 0;
        var (rig, hands) = Swordsman(14, h =>
        {
            h.Give(HandItem.AcademyDirk);
            h.Give(HandItem.RoundShield);
            h.Wear(HandItem.TrainingWand);
            kit = h.Give(SwordsmanSheet.HealingKit);
        }, ownBuffs: false);
        rig.Drops.Add(kit);
        rig.R.Api.UseShots(new OpenGround());
        rig.Die("Drudge Slinker");
        rig.Settle();
        rig.Facts.ObservedDeath = rig.Tally;
        var melee = new MeleeServer(rig, hands);
        melee.Stands(InTheWay, new Vector3(50, 28, 30)); // 8 m from where the walk to the corpse leaves him, and 2 m from the corpse
        var journey = new JourneyContext { Character = "Hazzard", Account = "test", Log = rig.Log, Travel = rig.Travel, Spells = rig.Caster.Table, Facts = rig.Facts, Dungeon = rig.Ground };
        var options = new DeathOptions { StartAt = DeathStages.Death, LeaveOnFailure = false, Fight = fightsOn, Travel = rig.Travel, Facts = rig.Facts, Journey = journey };
        var walk = new OnFoot(rig, melee);
        using var scenario = new DeathScenario(rig.Kit, rig.Caster.Table, options, walk, rig.Log, endSession: false, stages: DeathStages.Death | DeathStages.Rebuff | DeathStages.Corpse | DeathStages.Fight, fight: new FightOptions { Kills = 1, Loot = false, Ground = rig.Ground.Key });

        var status = ScenarioStatus.Running;
        for (var i = 0; i < 8000 && status == ScenarioStatus.Running; i++)
        {
            rig.Frame(null, ref status);
            melee.Pump();
            if (fightsOn && !melee.Knows(Later) && scenario.Stage == DeathScenario.HandlerStagePrefix + "fight")
            {
                melee.Stands(Later, new Vector3(50, 40, 30));
            }

            status = scenario.Step(rig.View, rig.Now);
        }

        Dump(rig, scenario.Handler!);
        Assert.Equal(ScenarioStatus.Succeeded, status);
        Assert.Equal((DeathRearm.Pack, DeathCorpse.Yes, 1), (scenario.Handler!.Rearm, scenario.Handler.Corpse, scenario.Handler.TripFightKills));
        Assert.Equal([kit], rig.PickUps);
        Assert.Equal(fightsOn ? [InTheWay, Later] : [InTheWay], melee.Attacks.Select(a => a.Target));
        Assert.All(melee.Attacks, a => Assert.Equal((CombatModes.Melee, Armed), (a.Mode, a.Hands)));
        Assert.All(melee.Attacks, a => Assert.InRange(a.Metres, 0, SwingReach.StickyMetres));
        Assert.Equal(melee.Attacks.Count, walk.Legs);
        Assert.Equal((0, 0), (walk.UnderHold, melee.Alive));
        Assert.Equal(Armed, hands.Hands);
        Assert.DoesNotContain($"mode:{CombatModes.Magic}", hands.Ops);
        Assert.DoesNotContain(rig.R.H.Net.Sends, x => x.Kind is FakeSendKind.CastTargetedSpell or FakeSendKind.CastUntargetedSpell);
    }

    /// <summary>
    /// ACE's side of his swings (Player_Melee.cs @95ef426d): an attack is taken while it holds no target, each swing lands one blow of three, and the attack ends after the swing in which its target fell.
    /// </summary>
    private sealed class MeleeServer(HandlerRig rig, HandsServer hands)
    {
        private const int BlowsToKill = 3;

        private readonly AttackRig _says = new(rig.R, 100);
        private readonly Dictionary<uint, int> _blowsLeft = [];
        private IEnumerator<double>? _attack;
        private double _due;
        private int _seen;

        /// <summary>The attacks it took: at what, from how far, in which mode and with what in his hands.</summary>
        public List<(uint Target, double Metres, int Mode, string Hands)> Attacks { get; } = [];

        public bool Holds => _attack is not null;

        public int Alive => _blowsLeft.Values.Count(left => left > 0);

        public bool Knows(uint guid) => _blowsLeft.ContainsKey(guid);

        /// <summary>A creature the ground is hunted for, in the cell he died in.</summary>
        public void Stands(uint guid, Vector3 at)
        {
            var kind = FightTargets.Of(rig.Ground)[0];
            var basis = ReducerHarness.Create(guid, ReducerHarness.Stamps(), new AcPosition(rig.CorpseCell, at, Quaternion.Identity), name: kind.Name);
            rig.R.H.R.Reducer.OnCreateObject(rig.R.H.R.Context, basis with { Weenie = basis.Weenie with { WeenieClassId = kind.Wcid, ItemType = 0x10, ObjectDescriptionFlags = 0x10 } }, isUpdate: false);
            _blowsLeft[guid] = BlowsToKill;
        }

        public void Pump()
        {
            var state = rig.R.H.State;
            var sends = rig.R.H.Net.Sends;
            for (; _seen < sends.Count; _seen++)
            {
                if (sends[_seen] is not { Kind: FakeSendKind.MeleeAttack, Guid: var target })
                {
                    continue;
                }

                Assert.False(Holds, "the server swallows an attack while it holds a target (Player_Melee.cs 99)");
                Assert.True(state.Objects.TryGet(target, out var it) && it.Position is not null);
                Attacks.Add((target, it!.Position!.Value.ToGlobal().DistanceTo(state.Self.Position!.Value.ToGlobal()), state.Self.Qualities.CombatMode, hands.Hands));
                (_attack, _due) = (Attack(target, it.Name).GetEnumerator(), rig.Now);
            }

            while (_attack is { } attack && rig.Now >= _due)
            {
                if (!attack.MoveNext())
                {
                    _attack = null;
                    break;
                }

                _due += attack.Current;
            }
        }

        private IEnumerable<double> Attack(uint target, string name)
        {
            while (true)
            {
                _says.OwnMotion(AttackRig.SlashMed, target);
                yield return 0.5;
                var left = --_blowsLeft[target];
                rig.R.Server((p, s) => AceWireWriters.UpdateHealth(p, s, target, (float)left / BlowsToKill));
                if (left > 0)
                {
                    _says.Hit(name);
                }
                else
                {
                    _says.Kill($"You slay {name}!");
                }

                yield return 1;
                if (left == 0)
                {
                    rig.R.H.R.Reducer.OnDeleteObject(rig.R.H.R.Context, new DeleteObjectMsg(target, 1));
                    _says.Done(AttackRig.Over);
                    yield break;
                }

                _says.Done(0);
                yield return 0.5;
                _says.Commence();
            }
        }
    }

    /// <summary>The ground's walk: straight, at the 4 m a second of a run.</summary>
    private sealed class OnFoot(HandlerRig rig, MeleeServer melee) : IFightWalk
    {
        private CellFrame? _goal;
        private double _last;

        public string? Failure => null;

        /// <summary>The walks to a place; the ground's round is not counted.</summary>
        public int Legs { get; private set; }

        /// <summary>The frames he walked while the server held a target of his.</summary>
        public int UnderHold { get; private set; }

        public void Prepare(IGameSessionView session, double now)
        {
        }

        public bool BeginLeg(IGameSessionView session, double now, out string description)
        {
            (_goal, _last, description) = (session.State.Self.Position, now, "a round of the one place he stands at");
            return true;
        }

        public bool BeginLegTo(IGameSessionView session, double now, in CellFrame goal, out string description)
        {
            (_goal, _last, description) = (goal, now, "on foot");
            Legs++;
            return true;
        }

        public FightWalkStatus Tick(IGameSessionView session, double now)
        {
            if (_goal is not { } goal || session.State.Self.Position is not { } here)
            {
                return FightWalkStatus.Idle;
            }

            UnderHold += melee.Holds ? 1 : 0;
            var way = goal.Origin - here.Origin;
            var step = (float)(4 * (now - _last));
            _last = now;
            var arrives = way.Length() <= Math.Max(step, 1e-3f);
            rig.StandAt(goal.CellId, arrives ? goal.Origin : here.Origin + (Vector3.Normalize(way) * step));
            _goal = arrives ? null : goal;
            return arrives ? FightWalkStatus.Arrived : FightWalkStatus.Walking;
        }

        public void Abandon() => _goal = null;

        public void Dispose()
        {
        }
    }

    /// <summary>Open ground: nothing stands between two places.</summary>
    private sealed class OpenGround : IShotCheck
    {
        public ShotVerdict Check(IGameSessionView session, uint spellId, uint target) => throw new NotSupportedException("a swing casts nothing");

        public ShotBody? Body(WorldObject o) => new ShotBody(1.8f, 0.4f, 0.4f);

        public BoltSweepResult? SweepPlayer(IGameSessionView session, in CellFrame from, in CellFrame to) => new BoltSweepResult(BoltLine.Clear, to);

        public CellFrame? FloorUnder(IGameSessionView session, in CellFrame at) => at;
    }
}
