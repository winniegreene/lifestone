using System.Numerics;
using Lifestone.Client.Movement;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.Tests.Session.Contracts;
using Lifestone.Client.World;
using Lifestone.Data.Animation;
using Lifestone.Data.Magic;
using Lifestone.Data.Physics.World;
using Lifestone.Data.World;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Fighter;

/// <summary>
/// The rig around the level up job's fight (<see cref="FightScenario"/>), played by a character of the swinging role on a dungeon's floor: what stands between him and a creature, the cells he may not enter, a walk that moves him, and
/// what a creature does to him.
/// </summary>
internal sealed partial class HuntScriptRig
{
    /// <summary>A cell of the default ground's floor, and one the walk may not enter (<c>black-spawn-den-aluvian.json</c>).</summary>
    public const uint FloorCell = 0x01050375, ForbiddenCell = 0x01050120;

    public const uint TuskerSlave = 1628;

    public const float BodyRadius = 0.4f;

    private InTheField _field = null!;

    /// <summary>The attacks the server swallowed because it already held a target (Player_Melee.cs 99 @95ef426d).</summary>
    public int SwallowedAttacks { get; private set; }

    /// <summary>A kit or a drink in use refuses an attack, and ends a run of swings at its next one (Player_Melee.cs 68, 262 @95ef426d).</summary>
    public bool BusyCounts { get; set; }

    /// <summary>The server answers no attack.</summary>
    public bool Deaf { get; set; }

    /// <summary>What an appraisal of the weapon in his hand shows, or null when it shows no weapon's figures.</summary>
    public AppraisalWeaponProfile? WeaponShows { get; set; }

    public FightScenario Fight => _field.Fight;

    public ScriptWalk Walk => _field.Walk;

    /// <summary>What may pass straight from one place to another; everything at first.</summary>
    public Func<Vector3, Vector3, bool> Passes { get; set; } = static (_, _) => true;

    /// <summary>The cell a place lies in, or 0 where there is no floor.</summary>
    public Func<Vector3, uint> CellAt { get; set; } = static _ => FloorCell;

    /// <summary>Runs until he stands on the floor of the default ground; the fight's first step comes after.</summary>
    /// <param name="options">The fight's options.</param>
    /// <param name="policy">Who he is; a swordsman by default.</param>
    /// <param name="ready">What stands there when he comes.</param>
    public static HuntScriptRig InAFight(FightOptions? options = null, CharacterPolicy? policy = null, Action<HuntScriptRig>? ready = null)
    {
        InTheField? field = null;
        var rig = new HuntScriptRig(
            log =>
            {
                return field = new InTheField(log, options ?? new FightOptions(), ready);
            },
            FighterTemplate.BrawlerName,
            4000)
        {
            BusyCounts = true,
            PlaceLifestone = false,
        };
        rig._field = field!;
        field!.Rig = rig;
        rig.Session.State.Policy = policy ?? Policies.Swordsman();
        rig.Session.Actions.UseShots(new Floor(rig));
        Assert.True(rig.RunUntil(() => field.Arrived, 60), rig.Tail());
        return rig;
    }

    public CellFrame Here => Session.State.Self.Position ?? throw new InvalidOperationException("he has no position");

    public bool ServerHolds => _attack != AttackKind.None;

    /// <summary>The attacks sent, in order.</summary>
    public IReadOnlyList<(uint Target, uint Height, float Power)> Attacks => [.. Sends.Where(s => s.Type == GameActionTypes.TargetedMeleeAttack).Select(s => (s.First, s.Second, BitConverter.UInt32BitsToSingle(s.Third)))];

    public int Drinks => Drunk(FighterKit.PotionWcid);

    public int StaminaDrinks => Drunk(FighterKit.StaminaPotionWcid);

    /// <summary>The uses of a stamina drink that reached the server.</summary>
    public int StaminaDrinksAsked { get; private set; }

    /// <summary>The uses his kits lost.</summary>
    public int KitsUsed => _kitUses.Values.Sum(left => 20 - left);

    /// <summary>His pack holds no healing kit.</summary>
    public void LosesHisKits() => _kitUses.Keys.ToList().ForEach(kit => ConsumeIfSpent(kit, 0));

    /// <summary>His pack holds no stamina drink.</summary>
    public void LosesHisStaminaDrinks() => _potionStacks.Keys.Where(IsStaminaPotion).ToList().ForEach(drink => ConsumeIfSpent(drink, 0));

    /// <summary>His pack holds no health drink.</summary>
    public void LosesHisHealthDrinks() => _potionStacks.Keys.Where(drink => !IsStaminaPotion(drink)).ToList().ForEach(drink => ConsumeIfSpent(drink, 0));

    private int Drunk(uint wcid) => Fighter.Items.Where(i => i.Kind.Wcid == wcid).Sum(i => i.Stack - PotionsLeft(i.Guid));

    public double MetresTo(uint guid) => Session.State.Objects.TryGet(guid, out var o) && o.Position is { } at ? at.ToGlobal().DistanceTo(Here.ToGlobal()) : double.NaN;

    public bool Lives(uint guid) => TargetLives(guid);

    public void MoveCreature(uint guid, Vector3 by)
    {
        if (TargetLives(guid) && Session.State.Objects.TryGet(guid, out var o) && o.Position is { } at)
        {
            var to = at.Frame.Origin + by;
            Moved(guid, o.Stamps, new CellFrame(CellAt(to) is not 0 and var cell ? cell : at.CellId, at.Frame with { Origin = to }));
        }
    }

    private readonly Dictionary<uint, (double Metres, double Angle, double Next)> _runners = [];
    private readonly ScriptedBodies _drawn = new();

    /// <summary>The creature runs round him <paramref name="metres"/> off, and the server reports it five times a second, while its body is still drawn where it stands now.</summary>
    public void RunsRound(uint guid, double metres)
    {
        _runners[guid] = (metres, 0, Now);
        Session.UseBodies(_drawn.Stand(guid, Session.State.Objects.TryGet(guid, out var o) ? o.Position!.Value : default));
    }

    private void RunRound()
    {
        foreach (var (guid, (metres, angle, next)) in _runners.ToArray())
        {
            if (Now >= next && Session.State.Objects.TryGet(guid, out var o) && o.Position is { } at)
            {
                var (sin, cos) = Math.SinCos(angle);
                MoveCreature(guid, Here.Frame.Origin + new Vector3((float)(metres * sin), (float)(metres * cos), 0) - at.Frame.Origin);
                _runners[guid] = (metres, angle + 0.25, Now + 0.2);
            }
        }
    }

    /// <summary>The creatures that go off as he comes: how many metres from him each keeps from the server's take of his attack until it lets go.</summary>
    public Dictionary<uint, double> KeepOff { get; } = [];

    private void GoOff(uint guid)
    {
        if (KeepOff.TryGetValue(guid, out var metres) && metres - MetresTo(guid) is > 0 and var by && Session.State.Objects.TryGet(guid, out var o) && o.Position is { } at)
        {
            MoveCreature(guid, Vector3.Normalize((at.Frame.Origin - Here.Frame.Origin) with { Z = 0 }) * (float)by);
        }
    }

    /// <summary>The server states the burden of the weapon in his hand (PropertyInt 5), which a swing's stamina goes by.</summary>
    public void WeaponWeighs(int burden)
    {
        var weapon = Fighter.At(EquipMask.MeleeWeapon).Single().Guid;
        Sink.OnPublicUpdatePropertyInt(Ctx, new PublicUpdatePropertyIntMsg(Next(0x30000 + weapon, 5), weapon, 5, burden));
    }

    /// <summary>His weapon goes from his hand into his pack, on the server and with no action of the client's.</summary>
    public void WeaponGoesToThePack() => Put(Fighter.At(EquipMask.MeleeWeapon).Single().Guid);

    public bool InHisHand(uint guid) => Fighter.At(EquipMask.MeleeWeapon).Any(i => i.Guid == guid);

    /// <summary>A blow of <paramref name="name"/> on him: the server's notice and his health after it.</summary>
    public void HitsHim(string name, uint damage)
    {
        Sink.OnDefenderNotification(Ctx, Header(0x01B2), new DefenderNotificationEvent(name, 0x4, 0.1, damage, 1, false, 0));
        VitalDelta(Health, -(int)damage);
    }

    public void HasStamina(uint stamina) => Vital(Stamina, stamina);

    /// <summary>He has a body for the keys, whose feet are on the ground as <paramref name="onGround"/> says.</summary>
    public void HasABody(Func<bool> onGround) => Session.Actions.Move.Bind(new HisBody(this, onGround), false);

    /// <summary>He rested lying down and stands again: the stance, the posture and the stop key, pressed as a rest presses them (<see cref="RestPose"/>).</summary>
    public void HasRestedLyingDown()
    {
        var move = Session.Actions.Move;
        HasABody(static () => true);
        _ = move.Command(CombatStances.NonCombat, true, ActionSource.Automation);
        _ = move.Command(VitalsKeeper.LieCommand, true, ActionSource.Automation);
        _ = move.Command(VitalsKeeper.LieCommand, false, ActionSource.Automation);
        _ = move.Command(MotionCommands.Ready, true, ActionSource.Automation);
    }

    public void HeDies(string by)
    {
        Finish();
        Vital(Health, 0);
        Sink.OnVictimNotification(Ctx, Header(0x01AC), new VictimNotificationEvent($"You were slain by {by}!"));
    }

    private void Moved(uint guid, in PhysicsTimestamps stamps, in CellFrame to) =>
        Sink.OnUpdatePosition(Ctx, new UpdatePositionMsg(guid, PositionFlags.Grounded, new AcPosition(to.CellId, to.Frame.Origin, to.Frame.Orientation), null, null, stamps.Instance, unchecked((ushort)(stamps.Position + 1)), stamps.Teleport, stamps.ForcePosition));

    /// <summary>The fight, once he stands on the floor.</summary>
    private sealed class InTheField(RecordingLogSink log, FightOptions options, Action<HuntScriptRig>? ready) : IScenario
    {
        private static readonly AcePosition Floor = new(FloorCell, 100, 20, 0);
        private ActionHandle? _login;
        private ActionHandle? _enter;
        private bool _asked;

        public HuntScriptRig Rig { get; set; } = null!;

        public ScriptWalk Walk { get; } = new();

        public FightScenario Fight { get; private set; } = null!;

        public bool Arrived { get; private set; }

        public string Name => "in-the-field";

        public string Stage => Fight?.Stage ?? "placed";

        public string? Failure => Fight?.Failure;

        public double? WhereMaxMetres => null;

        public long Unmatched => 0;

        public ScenarioStatus Step(IGameSessionView session, double now)
        {
            _login ??= session.Actions.Login(ActionSource.Host);
            if (!_login.IsCompleted)
            {
                return ScenarioStatus.Running;
            }

            _enter ??= session.Actions.EnterWorld(FighterGuid, ActionSource.Host);
            if (!_enter.IsCompleted || session.State.Self.Travel != SelfTravel.Present)
            {
                return ScenarioStatus.Running;
            }

            if (!_asked)
            {
                (_asked, Rig._where, Rig._teleportDue) = (true, Floor, true);
                return ScenarioStatus.Running;
            }

            if (!Arrived)
            {
                if (session.State.Self.Travel != SelfTravel.Present || session.State.Self.Position is not { CellId: FloorCell })
                {
                    return ScenarioStatus.Running;
                }

                Arrived = true;
                Walk.Rig = Rig;
                Fight = new FightScenario(GearKit.Of([]), new Dictionary<uint, SpellInfo>(), new BuffOptions(), options, Walk, log, endSession: false, stages: FightStages.Mode);
                ready?.Invoke(Rig);
            }

            return Fight.Step(session, now);
        }
    }

    /// <summary>A walk that goes straight at the speed of a run, over the floor there is.</summary>
    internal sealed class ScriptWalk : IFightWalk
    {
        private const double MetresASecond = 4;

        private CellFrame? _goal;
        private List<CellFrame>? _spots;

        public HuntScriptRig Rig { get; set; } = null!;

        /// <summary>The places he was sent to, in order.</summary>
        public List<CellFrame> Legs { get; } = [];

        /// <summary>The length of a leg of the tour.</summary>
        public float TourMetres { get; set; } = 2;

        /// <summary>A leg is under way.</summary>
        public bool Walking => _goal is not null;

        /// <summary>The frames he walked while the server held a target of his.</summary>
        public int UnderHold { get; private set; }

        /// <summary>Whether a way leads to a place.</summary>
        public Func<CellFrame, bool> Leads { get; set; } = static _ => true;

        /// <summary>Whether the way on foot between two cells is far round.</summary>
        public Func<uint, uint, bool> Round { get; set; } = static (_, _) => false;

        public bool FarRound(uint from, uint to) => Round(from, to);

        public IGroundTour? Tour { get; set; }

        public string? Failure { get; private set; }

        /// <summary>A spot every 2 m around where the fight began, as a floor's rooms give them.</summary>
        public IReadOnlyList<CellFrame> FloorSpots => _spots ??= [.. from x in Enumerable.Range(-6, 13) from y in Enumerable.Range(-6, 13) let at = new Vector3(100 + (2 * x), 20 + (2 * y), 0) select Rig.Here with { CellId = Rig.CellAt(at), Frame = new AcFrame(at, Quaternion.Identity) }];

        public void Prepare(IGameSessionView session, double now)
        {
        }

        public bool BeginLeg(IGameSessionView session, double now, out string description)
        {
            // a tour of two places
            var here = Rig.Here;
            return BeginLegTo(session, now, here with { Frame = here.Frame with { Origin = here.Frame.Origin + new Vector3(0, Legs.Count % 2 == 0 ? TourMetres : -TourMetres, 0) } }, out description);
        }

        public bool BeginLegTo(IGameSessionView session, double now, in CellFrame goal, out string description)
        {
            description = $"a leg to 0x{goal.CellId:X8} [{goal.Frame.Origin.X:0.0} {goal.Frame.Origin.Y:0.0}]";
            if (!Leads(goal))
            {
                Failure = "no way leads there";
                return false;
            }

            (_goal, Failure) = (goal, null);
            Legs.Add(goal);
            return true;
        }

        public FightWalkStatus Tick(IGameSessionView session, double now)
        {
            if (_goal is not { } goal)
            {
                return FightWalkStatus.Idle;
            }

            UnderHold += Rig.ServerHolds ? 1 : 0;
            var here = Rig.Here;
            var way = goal.Frame.Origin - here.Frame.Origin;
            var left = way.Length();
            var step = (float)(MetresASecond * HuntScriptRig.Step);
            var arrives = left <= step;
            var to = arrives ? goal.Frame.Origin : here.Frame.Origin + (way * (step / left));
            Rig.Moved(session.State.Self.Guid, session.State.Self.Stamps, here with { CellId = Rig.CellAt(to), Frame = here.Frame with { Origin = to } });
            if (!arrives)
            {
                return FightWalkStatus.Walking;
            }

            _goal = null;
            return FightWalkStatus.Arrived;
        }

        public void Abandon() => _goal = null;

        public bool HasClearLine(in CellFrame from, in CellFrame to) => Rig.Passes(from.Frame.Origin, to.Frame.Origin);

        public void Dispose()
        {
        }
    }

    /// <summary>A body for the keys, that stands where the server has him: the rig's own walk moves him.</summary>
    private sealed class HisBody(HuntScriptRig rig, Func<bool> onGround) : IPlayerMovementIntents
    {
        public CellFrame Position => rig.Here;

        public bool OnGround => onGround();

        public void HandleCommand(uint command, bool start, float speed = 1f)
        {
        }

        public void SetHoldRun(bool on)
        {
        }

        public void SetHoldSidestep(bool on)
        {
        }

        public void ToggleAutoRun()
        {
        }

        public void CommenceJump(double now)
        {
        }

        public void DoJump(double now)
        {
        }
    }

    /// <summary>The floor and its walls, for what a body may cross.</summary>
    private sealed class Floor(HuntScriptRig rig) : IShotCheck
    {
        public ShotVerdict Check(IGameSessionView session, uint spellId, uint target) => throw new NotSupportedException("a swing casts nothing");

        public ShotBody? Body(WorldObject o) => new ShotBody(1.8f, BodyRadius, BodyRadius);

        public BoltSweepResult? SweepPlayer(IGameSessionView session, in CellFrame from, in CellFrame to) =>
            rig.Passes(from.Origin, to.Origin) ? new BoltSweepResult(BoltLine.Clear, to) : new BoltSweepResult(BoltLine.Blocked, from);

        public CellFrame? FloorUnder(IGameSessionView session, in CellFrame at) => rig.CellAt(at.Origin) is not 0 and var cell ? at with { CellId = cell } : null;
    }
}
