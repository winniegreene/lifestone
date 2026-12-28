using System.Collections.Immutable;
using System.Globalization;
using System.Numerics;
using Lifestone.Client.Movement;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.Tests.Session.Fighter;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Client.World;
using Lifestone.Data.Animation;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Dat;
using Lifestone.Data.Magic;
using Lifestone.Data.Physics.World;
using Lifestone.Data.World;
using Lifestone.Net.Diagnostics;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The swordsman's level up job on one scripted server: the journey's own fight, buff, trip and sale stations, his hands by <see cref="HandsServer"/>, his casts by <see cref="ScriptedCaster"/>, and here what ACE does about the rest:
/// his swings, the creatures of a fixed timetable, their blows, corpses, the healing kit, the heartbeat and the /lifestone command. The bot's round and the way out are scripted. Nothing is drawn by chance.
/// </summary>
internal sealed partial class SwordsmanHour : IDisposable
{
    public const string Key = "tusker-cave";

    /// <summary>The seconds of a frame.</summary>
    public const double Frame = 0.1;

    private readonly DatSet _dats;
    private readonly ITestOutputHelper _output;
    private readonly ApWorld _w;
    private readonly WorldActionRig _r;
    private readonly IReadOnlyDictionary<uint, SpellInfo> _spells;
    private readonly ScriptedCaster _caster;
    private readonly HandsServer _hands;
    private readonly HourView _view;
    private readonly AutopilotScenario _autopilot;
    private readonly HourPosture _posture;
    private readonly List<(double At, Action Do)> _due = [];
    private int _seen;
    private int _wave;
    private double _quietSince = double.NaN;

    /// <summary>
    /// What comes at him in the ground, round and round: after so many quiet seconds, so many at once. Creatures stand in their place while he lies down, but for the one that comes upon him.
    /// </summary>
    private static readonly Wave[] Timetable =
    [
        new(15, 1), new(20, 1), new(10, 2), new(25, 1, Leaves: true), new(15, 2), new(30, 1), new(10, 1), new(20, 2),
        .. Enumerable.Repeat(new Wave(0, 2), 8), // no pause between them: his stamina runs down
        new(40, 1, Wakes: true), new(15, 2), new(20, 1), new(10, 1, Leaves: true),
    ];

    private readonly record struct Wave(double After, int Count, bool Leaves = false, bool Wakes = false);

    /// <param name="dats">The dats.</param>
    /// <param name="output">Where the test writes.</param>
    /// <param name="kits">The uses left in each healing kit he starts with; the last lies on top.</param>
    public SwordsmanHour(DatSet dats, ITestOutputHelper output, params int[] kits)
        : this(dats, output, 10_000, kits)
    {
    }

    public SwordsmanHour(DatSet dats, ITestOutputHelper output, int coins, int[] kits, CharacterPolicy? policy = null)
    {
        (_dats, _output) = (dats, output);
        _w = new ApWorld(Key, output, held: _ => 0);
        _r = _w.Trip.Vendor.R;
        _spells = SpellTableData.Load(dats).Spells;
        State.Policy = policy ??= Policies.Swordsman();
        var grown = new SpendClimb(dats, policy, policy.BuffBotRound, trips: true);
        grown.To(12);
        var q = grown.Qualities;
        uint[] known = [.. CharacterRole.Fighter.Buffs.Lines.SelectMany(l => l.Spells).Select(s => s.Id).Where(grown.H.State.Self.Spellbook.Knows)];
        _caster = new ScriptedCaster(_r, 1, 1, lines: [.. CharacterRole.Fighter.Buffs.Lines], known: known) { AnswerModes = false, ManaRegenPerSecond = 0, StaminaRegenPerSecond = 0, CeilingCost = true, SecondsOf = HerTables.FromDats(dats, "hazzard").CastSeconds! };
        foreach (var id in _caster.Table.Keys.ToArray())
        {
            _caster.Table[id] = _spells[id];
        }

        _r.Spells([.. _spells.Values]);
        _caster.TakenOff.AddRange(ScriptedCaster.PieceNames);
        _caster.MorePieces.AddRange(SwordsmanSheet.Plate.Select(p => p.Name));
        _r.H.Describe(new PlayerDescriptionMsg
        {
            IntProperties = ImmutableDictionary<uint, int>.Empty.Add(PlayerQualities.LevelProperty, 12).Add(SkillRules.JackOfAllTradesProperty, 1).Add(PlayerQualities.CoinValueProperty, coins),
            Int64Properties = ImmutableDictionary<uint, long>.Empty.Add(PlayerQualities.TotalExperienceProperty, q.TotalExperience).Add(PlayerQualities.AvailableExperienceProperty, q.AvailableExperience),
            Attributes = [.. q.Attributes.Values],
            Vitals = [.. q.Vitals.Values],
            Skills = [.. q.Skills.Values],
            Spells = known.ToImmutableDictionary(id => id, _ => 2f),
        });
        _r.CombatModeIs(CombatModes.NonCombat);
        _hands = new HandsServer(_r);
        foreach (var piece in SwordsmanSheet.Plate)
        {
            _hands.Wear(piece);
        }

        // SELECT type, value FROM weenie_properties_int WHERE object_Id = 12750 AND type IN (46, 47, 51)
        _hands.Wear(HandItem.AcademyDirk with { Ints = new Dictionary<uint, int> { [46] = 2, [47] = 6, [51] = 1 } });
        var shield = _hands.Wear(HandItem.RoundShield);
        _caster.ItemTargets[shield] = HandItem.RoundShield.Name;
        // SELECT type, value FROM weenie_properties_int WHERE object_Id = 689 AND type IN (1, 5, 11, 19)
        var iron = SwordsmanSheet.LeadScarabs with { Name = "Iron Scarab", Wcid = 689 };
        foreach (var item in new[] { HandItem.AcademyWand, SwordsmanSheet.FociOfArtifice, SwordsmanSheet.LeadScarabs, iron, SwordsmanSheet.PrismaticTapers })
        {
            _hands.Give(item);
        }

        foreach (var uses in kits)
        {
            // SELECT type, value FROM weenie_properties_int WHERE object_Id = 628 AND type IN (89, 90, 91): it boosts health by 50 and has 20 uses
            _kits[_hands.Give(SwordsmanSheet.HealingKit with { Flags = Remedies.HealerFlag, Ints = new Dictionary<uint, int> { [89] = 2, [90] = 50, [91] = 20, [92] = uses } })] = uses;
        }

        _posture = new HourPosture(this);
        _r.Api.Move.Bind(_posture, false);
        Health(int.MaxValue / 2);
        _caster.SetVitals(Most(MageTemplate.MaxMana), Most(MageTemplate.MaxStamina));

        _view = new HourView(_r, dats, _spells);
        _r.Api.UseShots(new OpenFloor());
        var options = new AutopilotOptions { CharacterPolicy = policy, Job = AutopilotJob.LevelUp, SelfBuffCutover = SelfBuffCutover.Off, LadderQuests = false, HourLoad = new CycleLoadSettings(true, 25, 150) }; // the load line at its top before the hour is over
        options.Leases.Arm(new HuntLease("h1", Key, new HuntUntil(HuntUntilKind.Level, 40), DateTimeOffset.UnixEpoch));
        var plan = AutopilotHostLogic.PlanFor(options, Ground);
        string[] arguments = ["--fight-loot"]; // as tools/climb.ps1 starts him
        var catalog = JourneyStations.Create(plan, arguments, dats, null, Ground, policy);
        var facts = Facts = new JourneyFacts { TeleportBudget = plan.TeleportBudget };
        JourneyContext? context = null;
        context = new JourneyContext
        {
            Character = plan.Character,
            Account = plan.Account,
            Log = _r.H.Log,
            Travel = new HourTravel(this, facts),
            Spells = _spells,
            Dungeon = Ground,
            Dats = dats,
            Facts = facts,
            Keeper = JourneyStations.CreateKeeper(plan, _view, _spells, arguments, _r.H.Log),
            Runners = new HourBody(this),
        };
        _w.Factory.ScriptedNeeds = spec => spec.Kind is StationKinds.BuffBot or StationKinds.RungChange or StationKinds.Bind ? null : catalog.Create(spec).Needs;
        _w.Factory.Script = spec => spec.Kind switch
        {
            StationKinds.Bind => null,
            StationKinds.BuffBot => Lasts(spec.Name, 45, LandRound, "word=sword"),
            StationKinds.RungChange => Lasts(spec.Name, 100, () => StandAt(Arrival), $"ground={Key} ok=yes fail=none"),
            _ => catalog.Create(spec).Start(context),
        };
        _autopilot = new AutopilotScenario(options, _w.Factory, context);
        _seen = _r.H.Net.Sends.Count;
    }

    public HuntingGround Ground => _w.Ground;

    public GameState State => _w.Trip.Vendor.State;

    public double Now => _r.H.R.Clock.Now;

    public AutopilotScenario Autopilot => _autopilot;

    public JourneyFacts Facts { get; }

    public IGameSessionView View => _view;

    /// <summary>The log's lines, each with the second it was written in.</summary>
    public List<(double At, string Category, string Text)> Log { get; } = [];

    private CellFrame Arrival => Standing(Ground.ArrivalDestination().Location.Position.CellId, Ground.ArrivalDestination().Location.Position.Local);

    private CellFrame Here => State.Self.Position!.Value;

    private bool InGround => Here.CellId >> 16 == Arrival.CellId >> 16;

    /// <summary>Steps the server and the job until <paramref name="until"/> says so or the job ends.</summary>
    public void Run(Func<bool> until, double seconds)
    {
        for (var end = Now + seconds; Now < end && !until();)
        {
            _r.Tick(Frame);
            _moved = false;
            Serve();
            Come();
            Creatures();
            Heartbeat();
            _hands.Auras = Now < _roundUntil ? RoundAuras : default;
            _hands.Pump();
            _caster.Pump();
            _w.Trip.Shops.Pump();
            Weigh();
            _r.Tick();
            var ended = _autopilot.Step(_view, Now) != ScenarioStatus.Running;
            for (var entries = _r.H.Log.Entries; Log.Count < entries.Count;)
            {
                var entry = entries[Log.Count];
                Log.Add((Now, entry.Category, entry.Message));
                _rests = entry.Message.StartsWith("vitals: rest for", StringComparison.Ordinal) || entry.Message.EndsWith("and rests on his feet", StringComparison.Ordinal)
                    || (_rests && !entry.Message.StartsWith("vitals: rest ended", StringComparison.Ordinal) && !(entry.Message.StartsWith("rest: ", StringComparison.Ordinal) && entry.Message.Contains("; ended: ", StringComparison.Ordinal)));
            }

            Count();
            if (ended)
            {
                return;
            }
        }
    }

    public void Dispose() => _autopilot.Dispose();

    /// <summary>He is through with the buff bot and his own pass: the way out of town.</summary>
    public bool WayOut => _roundUntil > 0 && _autopilot.State == AutopilotState.Travel;

    private void Serve()
    {
        for (var i = 0; i < _due.Count;)
        {
            if (_due[i].At > Now + 1e-9)
            {
                i++;
                continue;
            }

            var what = _due[i].Do;
            _due.RemoveAt(i);
            what();
        }

        var sends = _r.H.Net.Sends;
        for (; _seen < sends.Count; _seen++)
        {
            _acted |= sends[_seen].Kind is not (FakeSendKind.QueryHealth or FakeSendKind.Identify);
            Answer(sends[_seen]);
        }
    }

    private void Answer(in FakeSend send)
    {
        switch (send.Kind)
        {
            case FakeSendKind.Identify when !_hands.Owns(send.Guid):
                var asked = send.Guid;
                var shown = _treasures.TryGetValue(asked, out var found) ? _hands.Appraise(found) : new AceAppraisal { Success = true };
                _r.Server((p, s) => AceVendorWriters.IdentifyResponse(p, s, asked, shown));
                break;
            default:
                OnFight(in send);
                break;
        }
    }

    /// <summary>The next of the timetable, once the last ones are dead for as long as it says and he is in the ground.</summary>
    private void Come()
    {
        if (!InGround)
        {
            _quietSince = double.NaN;
            return;
        }

        if (_creatures.Values.Any(c => !c.Dead))
        {
            _quietSince = Now;
            return;
        }

        _quietSince = double.IsNaN(_quietSince) ? Now : _quietSince;
        var wave = Timetable[_wave % Timetable.Length];
        _quietSince += _posture.Lies && !wave.Wakes ? Frame : 0;
        if (Now - _quietSince < wave.After)
        {
            return;
        }

        for (var i = 0; i < wave.Count; i++)
        {
            Comes(16 + (4 * i), (_wave * 2.4) + (i * 1.5), wave.Leaves);
        }

        _wave++;
        _quietSince = Now;
    }

    private void At(double seconds, Action what) => _due.Add((Now + seconds, what));

    private static CellFrame Standing(uint cell, Vector3 at) => new(cell, new AcFrame(at, Quaternion.Identity));

    /// <summary>A portal puts him there; the client says that it has loaded the place, and the server shows him.</summary>
    private void StandAt(in CellFrame at)
    {
        _w.Trip.Vendor.TeleportHidden(at.CellId, at.Origin);
        if (!InGround)
        {
            LeaveGround();
        }

        At(Frame, () => _r.Api.LoginComplete());
        At(3 * Frame, _w.Trip.Vendor.Present);
    }

    /// <summary>A station that takes <paramref name="seconds"/> and then does <paramref name="what"/>.</summary>
    private ScriptedRun Lasts(string name, double seconds, Action what, string fields)
    {
        var began = double.NaN;
        var done = false;
        return new ScriptedRun(name, _ =>
        {
            began = double.IsNaN(began) ? Now : began;
            if (!done && Now - began >= seconds)
            {
                done = true;
                what();
            }

            return done && Now - began >= seconds + 1 ? ScenarioStatus.Succeeded : null;
        }, () => fields);
    }

    /// <summary>The buff bot's sword round lands on him, each line as the server states it.</summary>
    /// <summary>What the round's auras add to the damage and the time of the weapon in his hand.</summary>
    private static readonly (int Damage, int Time) RoundAuras = ((int)SwingRig.Mods[5996].Value, (int)SwingRig.Mods[6030].Value);

    private void LandRound()
    {
        _roundUntil = Now + 3600;
        foreach (var line in BuffBotWire.ForRecipient(CharacterRole.Fighter.BuffBotRound, State.Self.Name).Lines)
        {
            var info = _spells[line.SpellId];
            var (type, key, value) = SwingRig.Mods.TryGetValue(line.SpellId, out var mod) ? mod : (0x9001u, 1u, 0f);
            _r.Server((p, s) => AceM3Writers.MagicUpdateEnchantment(p, s, new AceEnchantment((ushort)line.SpellId, 1, (ushort)info.Category, 0, info.Power, 0.0, info.Duration, 0x50000777, 0f, 0f, 0.0, type, key, value, 0)));
        }
    }

    private sealed class HourView(WorldActionRig rig, DatSet dats, IReadOnlyDictionary<uint, SpellInfo> spells) : IGameSessionView
    {
        public GameState State => rig.H.State;

        public IEventBus Events => rig.H.R.Bus;

        public IActionApi Actions => rig.Api;

        public PlayerTools Tools => rig.Api.Tools;

        public SessionClock Clock => rig.H.R.Clock;

        public ActionLog ActionLog => rig.H.ActionLog;

        public AttackSequence Attack => rig.H.R.Reducer.Attack;

        public LinkStats Link => default;

        public DatSet? Dats => dats;

        public XpTableData? XpTable { get; } = XpTableData.Load(dats);

        public SkillTableData? SkillTable { get; } = SkillTableData.Load(dats);

        public bool SpellTableReady => true;

        public SpellInfo? Spell(uint id) => spells.GetValueOrDefault(id);

        public void CloseVendorWindow() => rig.H.R.Reducer.CloseOpenVendor("the player closed the vendor window");
    }

    /// <summary>His ways: home by his own command, to a shop and back to the ground in the script's seconds.</summary>
    private sealed class HourTravel(SwordsmanHour hour, JourneyFacts facts) : IJourneyTravel
    {
        private readonly JourneyTravel _own = new("Hazzard", facts, hour._r.H.Log, new HourBody(hour), null, hour.Ground);

        public bool Busy => _own.Busy;

        public void HoldWalk() => _own.HoldWalk();

        public void ReleaseWalk(double now) => _own.ReleaseWalk(now);

        public ITravelLeg GoTo(IGameSessionView session, TravelRequest request, double now)
        {
            if (request.Purpose == TravelPurpose.Home)
            {
                return _own.GoTo(session, request, now);
            }

            var at = request.Destination.Location.Position;
            var stop = request.Purpose == TravelPurpose.Vendor && request.ObjectGuid != 0 ? at.Local + (Vector3.UnitX * (float)Math.Min(ShopLeg.StandOff, request.Range)) : at.Local;
            return new Leg(hour, Standing(at.CellId, stop), request.Purpose == TravelPurpose.Ground ? 100 : 30);
        }

        private sealed class Leg(SwordsmanHour hour, CellFrame to, double seconds) : ITravelLeg
        {
            private double _left = seconds;

            public TravelMeans Means => TravelMeans.Run;

            public string? Failure => null;

            public string Fields => string.Empty;

            public TravelStatus Step(IGameSessionView session, double now)
            {
                var before = _left;
                _left -= Frame;
                if (before > 0 && _left <= 0)
                {
                    hour.StandAt(to);
                }

                return _left > -1 ? TravelStatus.Running : TravelStatus.Arrived;
            }

            public void Pause()
            {
            }

            public void Resume(double now)
            {
            }

            public void Dispose()
            {
            }
        }
    }

    /// <summary>His body: where the server has him, on his feet or lying, and whether a walk of the server's has him.</summary>
    private sealed class HourPosture(SwordsmanHour hour) : IPlayerMovementIntents
    {
        public bool Lies { get; set; }

        public CellFrame Position => hour.Here;

        public bool OnGround => true;

        public bool? ServerMoving => hour._charging;

        public void HandleCommand(uint command, bool start, float speed = 1f)
        {
            if (!start)
            {
                return;
            }

            if (command == MoveIntents.EndServerMoveCommand && hour._charging)
            {
                hour.Finish();
            }
            else if (command is VitalsKeeper.LieCommand or MotionCommands.Ready)
            {
                Lies = command == VitalsKeeper.LieCommand;
                hour.Motion(new ServerMotionState { MovementType = MovementType.Interpreted, Stance = hour.Stance, Style = hour.Stance, Forward = (ushort)command });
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

    /// <summary>The host's body: the walk of the fight, and no other.</summary>
    private sealed class HourBody(SwordsmanHour hour) : IJourneyRunnerHost, IJourneyWalks
    {
        public ITravelLeg Run(IGameSessionView session, TravelRequest request, double now) => throw new NotSupportedException("the hour walks to a shop and to the ground by its own seconds");

        public IFightWalk? FightWalk(JourneyContext context, HuntingGround ground) => new HourWalk(hour);

        public IHuntFollow? HuntFollow(JourneyContext context) => null;
    }

    /// <summary>A walk that goes straight at the speed of a run, over the open floor.</summary>
    private sealed class HourWalk(SwordsmanHour hour) : IFightWalk
    {
        private const double MetresASecond = 4;

        private CellFrame? _goal;
        private List<CellFrame>? _spots;
        private int _legs;

        public string? Failure => null;

        /// <summary>A spot every 4 m around the arrival, as a floor's rooms give them.</summary>
        public IReadOnlyList<CellFrame> FloorSpots => _spots ??= [.. from x in Enumerable.Range(-6, 13) from y in Enumerable.Range(-6, 13) select hour.Arrival with { Frame = hour.Arrival.Frame with { Origin = hour.Arrival.Origin + new Vector3(4 * x, 4 * y, 0) } }];

        public void Prepare(IGameSessionView session, double now)
        {
        }

        public bool BeginLeg(IGameSessionView session, double now, out string description)
        {
            // the tour: round a square of 24 m
            Vector3[] corners = [new(12, 12, 0), new(-12, 12, 0), new(-12, -12, 0), new(12, -12, 0)];
            return BeginLegTo(session, now, hour.Arrival with { Frame = hour.Arrival.Frame with { Origin = hour.Arrival.Origin + corners[_legs++ % corners.Length] } }, out description);
        }

        public bool BeginLegTo(IGameSessionView session, double now, in CellFrame goal, out string description)
        {
            description = string.Create(CultureInfo.InvariantCulture, $"a leg to 0x{goal.CellId:X8} [{goal.Origin.X:0.0} {goal.Origin.Y:0.0}]");
            _goal = goal;
            return true;
        }

        public FightWalkStatus Tick(IGameSessionView session, double now)
        {
            if (_goal is not { } goal)
            {
                return FightWalkStatus.Idle;
            }

            var here = hour.Here;
            var way = goal.Origin - here.Origin;
            var left = way.Length();
            const float Step = (float)(MetresASecond * Frame);
            var arrives = left <= Step;
            hour.Walk(arrives ? goal.Origin : here.Origin + (way * (Step / left)));
            if (!arrives)
            {
                return FightWalkStatus.Walking;
            }

            _goal = null;
            return FightWalkStatus.Arrived;
        }

        public void Abandon() => _goal = null;

        public void Dispose()
        {
        }
    }

    /// <summary>Bodies on an open floor: nothing stands between two places.</summary>
    private sealed class OpenFloor : IShotCheck
    {
        public ShotVerdict Check(IGameSessionView session, uint spellId, uint target) => new(ShotAnswer.NotChecked, "not asked");

        public ShotBody? Body(WorldObject o) => new ShotBody(1.8f, 0.4f, 0.4f);

        public BoltSweepResult? SweepPlayer(IGameSessionView session, in CellFrame from, in CellFrame to) => new BoltSweepResult(Lifestone.Data.Physics.World.BoltLine.Clear, to);

        public CellFrame? FloorUnder(IGameSessionView session, in CellFrame at) => at;
    }
}
