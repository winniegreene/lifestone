using System.Numerics;
using Lifestone.Client.Movement;
using Lifestone.Client.Session.Actions;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.State;
using Lifestone.Data.Animation;
using Lifestone.Data.Physics.World;
using Lifestone.Data.World;
using Lifestone.Net.Diagnostics;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Fighter;

/// <summary>What the server does with an accepted attack before its first swing.</summary>
internal enum Way
{
    /// <summary>It turns him to the target.</summary>
    Turn,

    /// <summary>It runs him at the target and he gets there.</summary>
    Charge,

    /// <summary>It runs him at the target and gives up after 15 m.</summary>
    ChargeCut,

    /// <summary>It runs him against something: only the client's body gives up.</summary>
    ChargeBlocked,
}

/// <summary>What one swing does.</summary>
internal enum Blow
{
    Hit,
    Evaded,

    /// <summary>It kills: the server sends the kill notice and no hit message (<c>Player.DamageTarget</c>, Player_Combat.cs:157 @95ef426d).</summary>
    Kill,
}

/// <summary>
/// ACE's melee loop on session time, state by state (<c>HandleActionTargetedMeleeAttack</c>, <c>Attack</c>, <c>OnAttackDone</c>, <c>HandleActionCancelAttack</c>, Player_Melee.cs @95ef426d), over the real reducer and the real action
/// layer (<see cref="AttackRig"/>). It answers what the client puts on the wire. What a swing does and how he gets to the target is each test's script, so nothing is drawn.
/// </summary>
internal sealed class SwingScriptRig : IGameSessionView
{
    public const uint Target = AttackRig.Reedshark;
    public const uint Other = AttackRig.Other;
    public const string TargetName = "Adult Reedshark";
    public const string OtherName = "Drudge Skulker";
    public const double StepSeconds = 0.05;
    public const double TurnSeconds = 0.6;
    public const double StrikeSeconds = 0.4;
    public const double SwingSeconds = 1.0;
    public const double ChargeSeconds = 1.5;
    public const float BodyRadius = 0.3f;
    private const uint Cell = 0x860201AD;
    private const ushort Ready = 0x03;
    private const uint Kit = 0x80000501;
    private const uint Potion = 0x80000502;
    private const uint YoureTooBusy = 0x1D;
    private const uint YouChargedTooFar = 0x3D;

    private static readonly Vector2[] Sides = [Vector2.UnitY, Vector2.UnitX, -Vector2.UnitX, -Vector2.UnitY];

    private readonly List<(double At, Action Do)> _due = [];
    private readonly Dictionary<uint, (string Name, bool Alive)> _creatures = [];
    private readonly Dictionary<uint, Vector2> _sides = [];
    private readonly List<float> _powers = [];
    private readonly Body _body = new();
    private readonly Shots _shots = new();
    private double _busyUntil = double.NegativeInfinity;
    private double _refillAt = double.NegativeInfinity;
    private int _read;
    private int _sequence;
    private ushort _stamp = 1;
    private uint _held;
    private bool _attacking;
    private bool _cancelled;
    private bool _charging;

    public SwingScriptRig()
    {
        A = new AttackRig();
        A.Api.Move.Bind(_body, runByDefault: false);
        A.Api.UseShots(_shots);
        A.W.Describe(pack: [new ContentDesc(Kit, 0), new ContentDesc(Potion, 0)]);
        A.W.Item(Kit, ReducerHarness.PlayerGuid);
        A.W.Item(Potion, ReducerHarness.PlayerGuid);
        A.Mode(2);
        A.W.Raw(AceWireWriters.PrivateUpdateVital(1, MageTemplate.MaxHealth, 0, 50, 0, 50));
        Place(Target, TargetName, 3.0f);
    }

    public AttackRig A { get; }

    public GameState State => A.W.H.State;

    public IEventBus Events => A.W.H.R.Bus;

    public IActionApi Actions => A.Api;

    public PlayerTools Tools => throw new NotSupportedException("a swing uses no player tool");

    public SessionClock Clock => A.W.H.R.Clock;

    public ActionLog ActionLog => A.W.H.ActionLog;

    public LinkStats Link => default;

    public AttackSequence Attack => A.Seq;

    public RecordingLogSink Log { get; } = new();

    /// <summary>How each accepted attack gets to its target, in order; then <see cref="Way.Turn"/>.</summary>
    public Queue<Way> Ways { get; } = new();

    /// <summary>What each swing does, in order; then <see cref="Blow.Hit"/>.</summary>
    public Queue<Blow> Blows { get; } = new();

    /// <summary>Where a charge leaves him: the metres left to the target.</summary>
    public float ChargeLeaves { get; set; } = 0.5f;

    /// <summary>The server says nothing at all.</summary>
    public bool Deaf { get; set; }

    /// <summary>How many attacks the server refuses with a line of text ("You cannot attack ...") before it takes one.</summary>
    public int Refusals { get; set; }

    /// <summary>The client gets a second end message this many seconds after the server sent it.</summary>
    public double LateEndDelay { get; set; }

    /// <summary>The server is slow: an attack it took shows no sign until this is false again.</summary>
    public bool Silent { get; set; }

    /// <summary>Second end messages the client has got.</summary>
    public int LateEndsRead { get; private set; }

    /// <summary>At the end of the swing under way the server sees the target out of its reach, for that moment only.</summary>
    public bool StepsOff { get; set; }

    /// <summary>Attacks the server swallowed without an answer.</summary>
    public int Swallowed { get; private set; }

    /// <summary>End messages sent for no target.</summary>
    public int SecondEnds { get; private set; }

    /// <summary>What the server holds, or 0.</summary>
    public uint Held => _held;

    public double Now => A.Api.Clock.Now;

    public int Asks => A.Net.Of(FakeSendKind.MeleeAttack).Count;

    public int Cancels => A.Net.Of(FakeSendKind.CancelAttack).Count;

    public bool LineClear
    {
        set => _shots.Passes = (_, _) => value;
    }

    /// <summary>Whether his body passes between two places.</summary>
    public Func<Vector3, Vector3, bool> Passes
    {
        set => _shots.Passes = value;
    }

    /// <summary>How high the floor is at a place; level where he looks for it unless a test says otherwise.</summary>
    public Func<Vector3, float> Floor
    {
        set => _shots.Floor = value;
    }

    /// <summary>False while the ground between the two is not streamed in.</summary>
    public bool GroundLoaded
    {
        set => _shots.Loaded = value;
    }

    public bool BodiesKnown
    {
        set => _shots.Known = value;
    }

    public Body Me => _body;

    public IEnumerable<string> Lines => Log.Entries.Where(e => e.Category == "swing").Select(e => e.Message);

    /// <summary>A creature <paramref name="gap"/> metres from his body, on a side of him where no other stands, so that none is in another's way.</summary>
    public void Place(uint guid, string name, float gap)
    {
        A.Creature(guid, name);
        _sides[guid] = Sides.First(s => !_creatures.Keys.Any(c => c != guid && _sides[c] == s));
        _creatures[guid] = (name, true);
        Step(guid, gap);
    }

    /// <summary>Moves a creature to <paramref name="gap"/> metres from his body, on its side of him.</summary>
    public void Step(uint guid, float gap)
    {
        var way = _sides[guid] * (gap + (2 * BodyRadius));
        Put(guid, ReducerHarness.Position(Cell, 10 + way.X, _body.Y + way.Y));
    }

    /// <summary>Something else at a place: a creature, unless its type, its flags or its state say otherwise.</summary>
    public void Stands(uint guid, string name, AcPosition at, uint type = ItemTypeIds.Creature, uint flags = 0x10, PhysicsState state = PhysicsState.None)
    {
        var basis = ReducerHarness.Create(guid, ReducerHarness.Stamps(), at, name: name, state: state);
        A.W.H.R.Reducer.OnCreateObject(A.W.H.R.Context, basis with { Weenie = basis.Weenie with { ItemType = type, ObjectDescriptionFlags = flags } }, isUpdate: false);
    }

    /// <summary>Moves a creature to a place.</summary>
    public void Put(uint guid, AcPosition at) =>
        A.W.H.R.Reducer.OnUpdatePosition(A.W.H.R.Context, new UpdatePositionMsg(guid, PositionFlags.Grounded, at, null, null, 1, ++_stamp, 1, 1));

    /// <summary>A creature dies by something else than his swing.</summary>
    public void Dies(uint guid)
    {
        _creatures[guid] = _creatures[guid] with { Alive = false };
        A.W.H.R.Reducer.OnUpdateMotion(A.W.H.R.Context, new UpdateMotionMsg(guid, 1, ++_stamp, 1, false, ReducerHarness.Motion(WorldObjectTable.DeadMotionLowWord)));
    }

    /// <summary>A creature goes out of the world.</summary>
    public void Vanishes(uint guid)
    {
        _creatures.Remove(guid);
        A.W.H.R.Reducer.OnDeleteObject(A.W.H.R.Context, new DeleteObjectMsg(guid, 1));
    }

    /// <summary>He is busy on the server: a kit's or a drink's motion (<c>Healer.DoHealMotion</c>, <c>Player.ApplyConsumable</c>).</summary>
    public void Busy(double seconds) => _busyUntil = Now + seconds;

    /// <summary>He uses a healing kit on himself, and its motion keeps him busy.</summary>
    public ActionHandle UseKit(double seconds) => Use(seconds, () => A.Api.UseWithTarget(Kit, ReducerHarness.PlayerGuid, ActionSource.Automation));

    /// <summary>He drinks a potion, and its motion keeps him busy.</summary>
    public ActionHandle Drink(double seconds) => Use(seconds, () => A.Api.Drink(Potion, ActionSource.Automation));

    private ActionHandle Use(double seconds, Func<ActionHandle> use)
    {
        var handle = use();
        Busy(seconds);
        After(seconds, () =>
        {
            A.W.UseDone();
            A.OwnMotion(Ready);
        });
        return handle;
    }

    /// <summary>He dies, and is dead until the test is over: the motion or the health says it (<c>Player.Die</c>, Player_Death.cs:150-242). The server is busy with it.</summary>
    public void HeDies(bool motion)
    {
        Busy(1000);
        if (motion)
        {
            A.OwnMotion(WorldObjectTable.DeadMotionLowWord);
        }
        else
        {
            A.W.Raw(AceWireWriters.PrivateUpdateAttribute2ndLevel(1, MageTemplate.MaxHealth + 1, 0));
        }
    }

    /// <summary>He leaves the world. The server's player goes with him.</summary>
    public void LeavesTheWorld()
    {
        Forgets();
        _held = 0;
        A.W.H.R.Reducer.OnCharacterLogOff(A.W.H.R.Context);
        A.Api.Reset();
    }

    /// <summary>The server ends the attack at its next step, and what the client sent just now crosses that end on the wire.</summary>
    public void EndsAsTheClientSends()
    {
        A.Tick();
        Forgets();
        AttackDone();
    }

    /// <summary>The server never does what it was about to do: no end message comes by itself.</summary>
    public void Forgets() => _due.Clear();

    /// <summary>The server holds a target the client knows nothing of.</summary>
    public void HoldsUnseen(uint guid)
    {
        _held = guid;
        _sequence++;
    }

    /// <summary>Goes on in steps of <see cref="StepSeconds"/>: the server's answers first, then the run's step. Stops when <paramref name="until"/> holds, and fails after <paramref name="seconds"/> without it.</summary>
    public void Run(SwingRun? run, double seconds, Func<bool>? until = null)
    {
        var end = Now + seconds;
        while (Now < end - 1e-6)
        {
            A.Tick(StepSeconds);
            Serve();
            _ = run?.Step(Now);
            A.Tick();
            Serve();
            if (until?.Invoke() == true)
            {
                return;
            }
        }

        Assert.True(until is null, $"not reached within {seconds} s; the run is {run?.State}, the server holds 0x{_held:X8}\n" + string.Join('\n', Lines));
    }

    private bool IsBusy => Now < _busyUntil;

    /// <summary>Whether a creature is alive on the server.</summary>
    public bool Lives(uint guid) => _creatures.TryGetValue(guid, out var c) && c.Alive;

    private bool InReach(uint guid) => State.Objects.TryGet(guid, out var o) && o.Position is { } at && Vector2.Distance(new Vector2(at.Origin.X, at.Origin.Y), new Vector2(_body.Position.Origin.X, _body.Position.Origin.Y)) - (2 * BodyRadius) <= SwingReach.StickyMetres;

    private void After(double seconds, Action what) => _due.Add((Now + seconds, what));

    private void Serve()
    {
        while (_read < A.Net.Sends.Count)
        {
            var send = A.Net.Sends[_read++];
            if (Deaf)
            {
                continue;
            }

            if (send.Kind == FakeSendKind.MeleeAttack)
            {
                OnAttack(send.Guid, send.Extent);
            }
            else if (send.Kind == FakeSendKind.CancelAttack)
            {
                OnCancel();
            }
        }

        for (var i = 0; i < _due.Count; i++)
        {
            if (_due[i].At <= Now + 1e-6)
            {
                var what = _due[i].Do;
                _due.RemoveAt(i--);
                what();
            }
        }
    }

    private void OnAttack(uint target, float power)
    {
        if (IsBusy)
        {
            A.W.WeenieError(YoureTooBusy);
            AttackDone();
            return;
        }

        _powers.Add(power);
        if (_attacking || (_held != 0 && Lives(_held)))
        {
            Swallowed++;
            return;
        }

        if (Refusals > 0 || !Lives(target))
        {
            if (Refusals-- > 0)
            {
                A.Transient("You cannot attack " + TargetName);
            }

            AttackDone();
            return;
        }

        _held = target;
        var sequence = ++_sequence;
        After(Math.Max(0, _refillAt - Now), () =>
        {
            if (Lives(target))
            {
                Begin(target, sequence);
            }
            else
            {
                AttackDone();
            }
        });
    }

    private void Begin(uint target, int sequence)
    {
        if (Silent)
        {
            After(StepSeconds, () => Begin(target, sequence));
            return;
        }

        var way = Ways.TryDequeue(out var next) ? next : Way.Turn;
        if (way == Way.Turn)
        {
            A.Approach(target, MovementType.TurnToObject);
            After(TurnSeconds, () => Swing(target, sequence, again: false));
            return;
        }

        A.Approach(target);
        _charging = true;
        _body.Moving = true;
        if (way == Way.ChargeBlocked)
        {
            After(3.0, () =>
            {
                // the client's own rule for a walk of the server's that gets nowhere
                _body.Moving = false;
                _body.StuckEnds++;
            });
            return;
        }

        After(ChargeSeconds, () =>
        {
            if (!_charging)
            {
                return;
            }

            _charging = false;
            _body.Moving = false;
            Step(target, ChargeLeaves);
            if (way == Way.Charge)
            {
                Swing(_held, _sequence, again: false);
                return;
            }

            A.W.WeenieError(YouChargedTooFar);
            OnCancel();
        });
    }

    private void Swing(uint target, int sequence, bool again)
    {
        if (_sequence != sequence)
        {
            return;
        }

        if (_held == 0)
        {
            SecondEnds++;
            After(LateEndDelay, () =>
            {
                A.Done(AttackRig.Over);
                LateEndsRead++;
            });
            return;
        }

        if (IsBusy || !Lives(target))
        {
            AttackDone();
            return;
        }

        _attacking = true;
        if (again)
        {
            A.Commence();
        }

        A.OwnMotion(AttackRig.SlashMed, target);
        After(StrikeSeconds, () => Strike(target));
        After(SwingSeconds, () =>
        {
            _attacking = false;
            var power = FetchPower();
            _refillAt = Now + power;
            var near = InReach(target) && !StepsOff;
            StepsOff = false;
            if (Lives(target) && near && !IsBusy && !_cancelled)
            {
                A.Done(0);
                After(power, () => Swing(target, sequence, again: true));
            }
            else
            {
                AttackDone();
            }
        });
    }

    private void Strike(uint target)
    {
        var name = _creatures.TryGetValue(target, out var c) ? c.Name : string.Empty;
        switch (Blows.TryDequeue(out var blow) ? blow : Blow.Hit)
        {
            case Blow.Hit:
                A.Hit(name);
                break;
            case Blow.Evaded:
                A.Evade(name);
                break;
            case Blow.Kill:
                A.Kill($"You have killed {name}!");
                Dies(target);
                break;
        }
    }

    private float FetchPower()
    {
        if (_powers.Count > 1)
        {
            _powers.RemoveAt(0);
        }

        return _powers.Count > 0 ? _powers[0] : 0.5f;
    }

    private void AttackDone()
    {
        A.Done(AttackRig.Over);
        _held = 0;
        _powers.Clear();
        _cancelled = false;
    }

    private void OnCancel()
    {
        if (_attacking)
        {
            _cancelled = true;
        }
        else if (_held != 0)
        {
            AttackDone();
        }

        if (_charging)
        {
            // cancel_moveto: the server's own charge stops, and nothing tells the client's body
            _charging = false;
            A.W.WeenieError(AttackRig.Over);
        }
    }

    /// <summary>His body on the client.</summary>
    internal sealed class Body : IPlayerMovementIntents
    {
        public float Y { get; set; } = 20f;

        public bool Moving { get; set; }

        public bool Airborne { get; set; }

        public int StuckEnds { get; set; }

        /// <summary>The taps that ended a walk of the server's.</summary>
        public int Taps { get; private set; }

        /// <summary>A tap does not stop him yet: the test does, by <see cref="Moving"/>.</summary>
        public bool RunsOn { get; set; }

        /// <summary>A place of its own, instead of <see cref="Y"/>.</summary>
        public CellFrame? At { get; set; }

        public CellFrame Position => At ?? new(Cell, new AcFrame(new Vector3(10, Y, 30), Quaternion.Identity));

        public bool OnGround => !Airborne;

        public bool? ServerMoving => Moving;

        public int ServerMoveToStuckEnds => StuckEnds;

        public string? LastServerMoveToEnd => StuckEnds > 0 ? "no progress" : null;

        public void HandleCommand(uint command, bool start, float speed = 1f)
        {
            if (command == MoveIntents.EndServerMoveCommand && start)
            {
                Moving = RunsOn;
                Taps++;
            }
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

    private sealed class Shots : IShotCheck
    {
        public Func<Vector3, Vector3, bool> Passes { get; set; } = (_, _) => true;

        public Func<Vector3, float> Floor { get; set; } = at => at.Z;

        public bool Loaded { get; set; } = true;

        public bool Known { get; set; } = true;

        public ShotVerdict Check(IGameSessionView session, uint spellId, uint target) => throw new NotSupportedException("a swing casts nothing");

        public ShotBody? Body(WorldObject o) => Known ? new ShotBody(1.8f, BodyRadius, BodyRadius) : null;

        public BoltSweepResult? SweepPlayer(IGameSessionView session, in CellFrame from, in CellFrame to) =>
            !Loaded ? new BoltSweepResult(BoltLine.NotAttached, from) : Passes(from.Origin, to.Origin) ? new BoltSweepResult(BoltLine.Clear, to) : new BoltSweepResult(BoltLine.Blocked, from);

        public CellFrame? FloorUnder(IGameSessionView session, in CellFrame at) =>
            Loaded && Floor(at.Origin) is var z && MathF.Abs(z - at.Origin.Z) <= PhysicsWorld.GroundProbeRise ? at with { Frame = at.Frame with { Origin = at.Origin with { Z = z } } } : null;
    }
}
