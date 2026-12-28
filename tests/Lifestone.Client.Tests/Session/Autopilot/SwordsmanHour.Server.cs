using System.Globalization;
using System.Numerics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.State;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Client.World;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.World;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>ACE's side of the hour (@95ef426d). The figures of the fight are the simulator's for him at level 12 under the bot's round (<c>tools/fight-sim.ps1 matchup 1627</c>).</summary>
internal sealed partial class SwordsmanHour
{
    // his swing: ThrustLow, 0.400 s to the strike, 1.133 s of motion and 0.333 s to fill the bar
    private const double StrikeSeconds = 0.4, SwingSeconds = 1.133, RefillSeconds = 0.333;

    // the creature: one attack in 60 / 21.1 s
    private const double AttackSeconds = 2.84;
    private const int CreatureHealth = 110, MeanHit = 3;

    // SELECT value FROM weenie_properties_int WHERE object_Id = 1627 AND type = 146
    private const int KillExperience = 5000;

    // SELECT type, value FROM weenie_properties_float WHERE object_Id = 1 AND type IN (3, 4, 5): what he gets back at a heartbeat of 5 s
    private const double HeartbeatSeconds = 5, HealthRate = 0.3, StaminaRate = 3, ManaRate = 1;

    private const uint YoureTooBusy = 0x1D, ActionCancelled = 0x36, YouChargedTooFar = 0x3D;
    private const ushort ThrustLow = 0x59, AttackHigh1 = 0x62;
    private const double StickyMetres = 0.6, BodyMetres = 0.8, ReachMetres = 2, RunMetresASecond = 4.5, ChargeMetres = 15;

    /// <summary>What his swings do to a creature, one after another: 16 to 32, one in ten critical for 64.</summary>
    private static readonly int[] Hits = [24, 18, 30, 21, 27, 64, 16, 32, 25, 22];

    /// <summary>What a creature's attacks do to him, one after another: three in fourteen land.</summary>
    private static readonly int[] Blows = [0, 0, 3, 0, 0, 0, 0, 1, 0, 0, 0, 5, 0, 0];

    private readonly Dictionary<uint, Creature> _creatures = [];
    private readonly Dictionary<uint, Corpse> _corpses = [];
    private readonly Dictionary<(PrivateUpdateKind Kind, uint Key), byte> _private = [];
    private readonly Dictionary<uint, int> _kits = [];
    private readonly HashSet<uint> _bought = [];
    private readonly Dictionary<uint, HandItem> _treasures = [];
    private readonly Dictionary<uint, (RemedyWare Ware, int Left)> _drinks = [];
    private readonly double[] _partial = new double[3];
    private double _beatAt = HeartbeatSeconds;
    private double _busyUntil;
    private double _roundUntil;
    private uint _guid = 0x80030000;
    private uint _event = 40_000;
    private ushort _movement = 100;
    private uint _held;
    private uint _open;
    private int _serial;
    private bool _charging;
    private bool _swinging;
    private bool _cancelled;
    private bool _moved;
    private bool _reaching;
    private int _castsSent;
    private Vector3 _chargeFrom;

    public int Kills { get; private set; }

    /// <summary>What he may swing with, as <see cref="HandsServer.Hands"/> names it.</summary>
    public HashSet<string> Arms { get; } = ["Academy Dirk + Round Shield"];

    public string Hands => _hands.Hands;

    /// <summary>What lies on the corpse of the next one that falls, beside what lies on every corpse.</summary>
    public HandItem? Treasure { get; set; }

    /// <summary>When the last of them died.</summary>
    public double LastKill { get; private set; }

    /// <summary>When one of them last struck at him.</summary>
    public double LastAttack { get; private set; }

    public int Swings { get; private set; }

    public int KitsUsed { get; private set; }

    public int HealthLost { get; private set; }

    public uint HealthNow => _caster.Health;

    /// <summary>The creatures that live.</summary>
    public int Living => _creatures.Values.Count(c => !c.Dead);

    /// <summary>The attacks he asked for while the server held him to another.</summary>
    public int Swallowed { get; private set; }

    /// <summary>The asks the server answered with "too busy".</summary>
    public int TooBusy { get; private set; }

    /// <summary>What he sent while the server held his attack.</summary>
    public SortedDictionary<FakeSendKind, int> SentWhileHeld { get; } = [];

    /// <summary>The kits he began with and still holds.</summary>
    public int Kits => _kits.Keys.Count(k => !_bought.Contains(k));

    /// <summary>The uses left in the kits of the healer.</summary>
    public int BoughtUses => _kits.Where(k => _bought.Contains(k.Key)).Sum(k => k.Value);

    /// <summary>What he used of the healer's wares, by weenie class id: uses of kits, and drinks.</summary>
    public SortedDictionary<uint, int> Used { get; } = [];

    /// <summary>What was wrong: his hands or a lapsed line of his own at a swing, a rest beside a creature, or his health at 0.</summary>
    public List<string> Wrong { get; } = [];

    private GameStateReducer Reducer => _r.H.R.Reducer;

    private int Mode => State.Self.Qualities.CombatMode;

    private bool Busy => Now < _busyUntil - 1e-9;

    /// <summary>The creatures' attacks go on, and he evades each one.</summary>
    public bool EvadesAll { get; set; }

    /// <summary>The motion of their attacks names nobody, as an archer's aim does (<c>Monster_Missile.LaunchMissile</c>).</summary>
    public bool AttacksNameNobody { get; set; }

    /// <summary>His health as the server states it, with no blow told.</summary>
    public void HealthIs(uint health) => _caster.SetHealth(health);

    /// <summary>One blow more of the creature that is on him.</summary>
    public void Smite(int blow) => Lands(_creatures.Values.First(c => !c.Dead && !c.Asleep), blow);

    /// <summary>A blow of something he cannot see, so nothing says how long it takes to fell.</summary>
    public void StrikesUnseen(int blow)
    {
        _r.Server((p, s) => AceM3Writers.DefenderNotification(p, s, "Unseen One", 4, 0.1, (uint)blow, 4, false, 0));
        Health(-blow);
    }

    /// <summary>Another of the kind that stands so far off and does nothing until he strikes it.</summary>
    public void Sleeper(double metres) => Stands(metres, 0, leaves: false).Asleep = true;

    /// <summary>So many more that come at him from so far off.</summary>
    public void Runners(double metres, int count)
    {
        for (var i = 0; i < count; i++)
        {
            Comes(metres, i * 1.5, leaves: false);
        }
    }

    private bool Lives(uint guid) => _creatures.TryGetValue(guid, out var c) && !c.Dead;

    private double MetresTo(Vector3 at) => Vector2.Distance(new(at.X, at.Y), new(Here.Origin.X, Here.Origin.Y));

    private GameEventHeader Event(uint type) => new(WorldActionRig.Player, ++_event, type);

    private void OnFight(in FakeSend send)
    {
        var (guid, target) = (send.Guid, send.Target);
        if (_held != 0)
        {
            SentWhileHeld[send.Kind] = SentWhileHeld.GetValueOrDefault(send.Kind) + 1;
        }

        switch (send.Kind)
        {
            case FakeSendKind.MeleeAttack:
                if (!Arms.Contains(_hands.Hands))
                {
                    Wrong.Add(string.Create(CultureInfo.InvariantCulture, $"{Now:0.0}: swings with '{_hands.Hands}' in his hands"));
                }

                OnAttack(guid);
                break;
            case FakeSendKind.CancelAttack:
                if (_swinging)
                {
                    _cancelled = true;
                }
                else if (_held != 0)
                {
                    Finish();
                }

                break;
            case FakeSendKind.QueryHealth when _creatures.TryGetValue(guid, out var asked):
                _r.Server((p, s) => AceWireWriters.UpdateHealth(p, s, guid, (float)asked.Health / CreatureHealth));
                break;
            case FakeSendKind.UseWithTarget when _kits.ContainsKey(guid):
                UseKit(guid);
                break;
            case FakeSendKind.Use when _drinks.ContainsKey(guid):
                Drink(guid);
                break;
            case FakeSendKind.CastTargetedSpell:
                _castsSent++;
                Casts.Add((Now, _autopilot.State, (uint)send.Index, guid));
                break;
            case FakeSendKind.Use when _corpses.TryGetValue(guid, out var corpse):
                UseCorpse(corpse);
                break;
            case FakeSendKind.NoLongerViewingContents when _open == guid:
                Close();
                break;
            case FakeSendKind.PutItemInContainer when _corpses.Values.FirstOrDefault(c => c.Items.Any(i => i.Guid == guid)) is { } from:
                var into = uint.Parse(target!, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                _reaching = true;
                At(1.35, () => PickUp(from, guid, into));
                break;
            case FakeSendKind.TeleToLifestone:
                GoHome();
                break;
            case FakeSendKind.RaiseAttribute or FakeSendKind.RaiseVital or FakeSendKind.RaiseSkill:
                Raise(send.Kind, guid, send.Amount);
                break;
        }
    }

    // ---- a run of swings (Player_Melee.cs)
    private void OnAttack(uint target)
    {
        if (Busy)
        {
            TooBusy++;
            _r.WeenieError(YoureTooBusy);
            Done(ActionCancelled);
            return;
        }

        if (Mode != CombatModes.Melee || !Lives(target))
        {
            Done(ActionCancelled);
            return;
        }

        if (_held != 0)
        {
            Swallowed++;
            return;
        }

        (_held, _chargeFrom) = (target, Here.Origin);
        Charge(++_serial, first: true);
    }

    private void Charge(int serial, bool first)
    {
        if (serial != _serial)
        {
            return;
        }

        if (!Lives(_held))
        {
            Finish();
            return;
        }

        var to = _creatures[_held].At;
        var gap = MetresTo(to) - BodyMetres;
        if (gap <= StickyMetres)
        {
            Swing(serial, again: false);
            return;
        }

        if (MetresTo(_chargeFrom) > ChargeMetres)
        {
            _r.WeenieError(YouChargedTooFar);
            Finish();
            return;
        }

        if (first)
        {
            _charging = true;
            Motion(new ServerMotionState { MovementType = MovementType.MoveToObject, Stance = Stance, MoveTo = new MoveToData(_held, Here.CellId, to, default, 1f) });
        }

        var way = to - Here.Origin;
        Walk(Here.Origin + (way * (float)(Math.Min(RunMetresASecond * Frame, gap - (StickyMetres / 2)) / way.Length())));
        At(Frame, () => Charge(serial, first: false));
    }

    private void Swing(int serial, bool again)
    {
        if (serial != _serial)
        {
            return;
        }

        if (Busy || Mode != CombatModes.Melee || !Lives(_held))
        {
            Finish();
            return;
        }

        if (again)
        {
            Reducer.OnCommenceAttack(_r.H.R.Context, Event(GameEventTypes.CombatCommenceAttack), default);
        }

        Swings++;
        Wrong.AddRange(Casts.GroupBy(c => (c.Spell, c.On)).Where(l => Now - l.Last().At > _spells[l.Key.Spell].Duration).Select(l => string.Create(CultureInfo.InvariantCulture, $"{Now:0.0}: swings without {_spells[l.Key.Spell].Name}")));
        (_charging, _swinging) = (false, true);
        Stamina(-1);
        Motion(new ServerMotionState { MovementType = MovementType.Interpreted, Stance = Stance, Style = Stance, Forward = ThrustLow, MotionFlags = MotionFlags.StickToObject, StickyGuid = _held });
        At(StrikeSeconds, () => Strike(serial));
        At(SwingSeconds, () =>
        {
            if (serial != _serial)
            {
                return;
            }

            _swinging = false;
            if (_cancelled || Busy || !Lives(_held) || MetresTo(_creatures[_held].At) > ReachMetres)
            {
                Finish();
                return;
            }

            Done(0);
            At(RefillSeconds, () => Swing(serial, again: true));
        });
    }

    private void Finish()
    {
        _serial++;
        (_held, _charging, _swinging, _cancelled) = (0, false, false, false);
        Done(ActionCancelled);
    }

    private void Done(uint error) => Reducer.OnAttackDone(_r.H.R.Context, Event(GameEventTypes.AttackDone), new AttackDoneEvent(error));

    private ushort Stance => (ushort)(Mode == CombatModes.Melee ? CombatStances.SwordShieldCombat : 0x3D);

    private void Motion(ServerMotionState motion) => Reducer.OnUpdateMotion(_r.H.R.Context, new UpdateMotionMsg(WorldActionRig.Player, 1, ++_movement, 1, false, motion));

    private void Strike(int serial)
    {
        if (serial != _serial || !Lives(_held))
        {
            return;
        }

        var creature = _creatures[_held];
        var hit = Math.Min(Hits[Swings % Hits.Length], creature.Health);
        creature.Health -= hit;
        creature.Asleep = false;
        _r.Server((p, s) => AceWireWriters.UpdateHealth(p, s, creature.Guid, (float)creature.Health / CreatureHealth));
        if (creature.Health == 0)
        {
            Kill(creature);
            return;
        }

        _r.Server((p, s) => AceM3Writers.AttackerNotification(p, s, creature.Name, 0x2, (double)hit / CreatureHealth, (uint)hit, hit == 64, 0));
    }

    private void Kill(Creature creature)
    {
        Kills++;
        LastKill = Now;
        creature.Dead = true;
        _r.Server((p, s) => AceM3Writers.KillerNotification(p, s, $"You have killed {creature.Name}!"));
        Earn(KillExperience);
        var stamps = State.Objects.TryGet(creature.Guid, out var body) ? body.Stamps : default;
        Reducer.OnUpdateMotion(_r.H.R.Context, new UpdateMotionMsg(creature.Guid, stamps.Instance, unchecked((ushort)(stamps.Movement + 1)), stamps.ServerControl, false, new ServerMotionState { MovementType = MovementType.Interpreted, Stance = 0x3D, Style = 0x3D, Forward = 0x11 }));
        At(0.54, () =>
        {
            if (!_creatures.ContainsKey(creature.Guid))
            {
                return;
            }

            Fall(creature);
            Reducer.OnDeleteObject(_r.H.R.Context, new DeleteObjectMsg(creature.Guid, 1));
            _creatures.Remove(creature.Guid);
        });
    }

    // ---- creatures

    /// <summary>A creature that comes at him from <paramref name="metres"/> away, by the server's order to move to him (<c>Monster_Navigation.StartTurn</c>).</summary>
    private void Comes(double metres, double side, bool leaves)
    {
        Chases(Stands(metres, side, leaves));
    }

    private void Chases(Creature c)
    {
        c.Chasing = true;
        Moves(c, new ServerMotionState { MovementType = MovementType.MoveToObject, MoveTo = new MoveToData(WorldActionRig.Player, Here.CellId, Here.Origin, default, 1f) });
    }

    private void Moves(Creature c, ServerMotionState motion)
    {
        if (State.Objects.TryGet(c.Guid, out var body))
        {
            Reducer.OnUpdateMotion(_r.H.R.Context, new UpdateMotionMsg(c.Guid, body.Stamps.Instance, unchecked((ushort)(body.Stamps.Movement + 1)), body.Stamps.ServerControl, false, motion));
        }
    }

    private Creature Stands(double metres, double side, bool leaves)
    {
        var at = Here.Origin + new Vector3((float)(metres * Math.Cos(side)), (float)(metres * Math.Sin(side)), 0);
        var creature = new Creature(++_guid, Ground.Targets[0].Name, at) { Leaves = leaves };
        _creatures[creature.Guid] = creature;
        var basis = ReducerHarness.Create(creature.Guid, ReducerHarness.Stamps(), new AcPosition(Here.CellId, at, Quaternion.Identity), name: creature.Name, itemType: ItemTypeIds.Creature);
        Reducer.OnCreateObject(_r.H.R.Context, basis with { Weenie = basis.Weenie with { WeenieClassId = Ground.Targets[0].Wcid, ObjectDescriptionFlags = WorldObjectTable.AttackableFlag } }, isUpdate: false);
        return creature;
    }

    private void Creatures()
    {
        foreach (var c in _creatures.Values.Where(c => !c.Dead && !c.Asleep).ToArray())
        {
            // one that leaves goes back the way it came once it is half dead, stands there, and comes again
            if (c.Leaves && c.Health < CreatureHealth / 2 && double.IsNaN(c.Left))
            {
                (c.Left, c.Goal) = (Now, c.At + (Vector3.Normalize(c.At - Here.Origin) * 9));
            }

            var away = Now - c.Left < 8;
            var goal = away ? c.Goal : Here.Origin;
            var way = goal - c.At;
            var left = way.Length() - (away ? 0 : (float)BodyMetres);
            if (left > (away ? 0.1 : StickyMetres))
            {
                if (!away && !c.Chasing)
                {
                    Chases(c);
                }

                c.At += way * (float)(Math.Min(RunMetresASecond * Frame, left) / way.Length());
                Tell(c);
            }
            else if (!away && Now >= c.NextAttack)
            {
                c.NextAttack = Now + AttackSeconds;
                Attack(c);
            }
        }
    }

    /// <summary>What he leaves behind goes out of his sight.</summary>
    private void LeaveGround()
    {
        foreach (var guid in _creatures.Keys.Concat(_corpses.Keys).ToArray())
        {
            Reducer.OnDeleteObject(_r.H.R.Context, new DeleteObjectMsg(guid, 1));
        }

        _creatures.Clear();
        _corpses.Clear();
        _open = 0;
    }

    private void Tell(Creature c)
    {
        if (State.Objects.TryGet(c.Guid, out var o))
        {
            Reducer.OnUpdatePosition(_r.H.R.Context, new UpdatePositionMsg(c.Guid, PositionFlags.Grounded, new AcPosition(Here.CellId, c.At, Quaternion.Identity), null, null, o.Stamps.Instance, unchecked((ushort)(o.Stamps.Position + 1)), o.Stamps.Teleport, o.Stamps.ForcePosition));
        }
    }

    /// <summary>Its attack takes 1 stamina whether it lands or not (<c>Player.TakeDamage</c>, <c>Player.OnEvade</c>). At none his defence is 0 and each one lands (<c>GetEffectiveDefenseSkill</c>).</summary>
    private void Attack(Creature c)
    {
        (LastAttack, c.Chasing) = (Now, false);
        var strike = new ServerMotionState { MovementType = MovementType.Interpreted, Stance = 0x3C, Style = 0x3C, Forward = AttackHigh1 };
        Moves(c, AttacksNameNobody ? strike : strike with { MotionFlags = MotionFlags.StickToObject, StickyGuid = WorldActionRig.Player }); // Monster_Melee.DoSwingMotion
        var blow = EvadesAll ? 0 : Blows[c.Attacks++ % Blows.Length];
        blow = _caster.Stamina == 0 ? Math.Max(blow, MeanHit) : blow;
        Stamina(-1);
        if (blow == 0)
        {
            _r.Server((p, s) => AceM3Writers.EvasionDefenderNotification(p, s, c.Name));
            return;
        }

        Lands(c, blow);
    }

    private void Lands(Creature c, int blow)
    {
        HealthLost += blow;
        _r.Server((p, s) => AceM3Writers.DefenderNotification(p, s, c.Name, 0x4, (double)blow / Most(MageTemplate.MaxHealth), (uint)blow, 1, false, 0));
        Health(-blow);
        if (_caster.Health == 0)
        {
            Wrong.Add(string.Create(CultureInfo.InvariantCulture, $"{Now:0.0}: he dies"));
        }
    }

    // ---- a corpse and what is on it
    private void Fall(Creature creature)
    {
        var corpse = new Corpse(++_guid, creature.At);
        _corpses[corpse.Guid] = corpse;

        // SELECT type, value FROM weenie_properties_int WHERE object_Id = 351 AND type IN (1, 5); the value is a treasure's, not the weenie's
        corpse.Items.Add((++_guid, "Long Sword", 351, 0x1, 7500, 450));
        if (Treasure is { } found)
        {
            corpse.Items.Add((++_guid, found.Name, found.Wcid, found.ItemType, found.Value, (ushort)found.Burden));
            (_treasures[_guid], Treasure) = (found, null);
        }

        var basis = ReducerHarness.Create(corpse.Guid, ReducerHarness.Stamps(), new AcPosition(Here.CellId, creature.At, Quaternion.Identity), name: "Corpse of " + creature.Name, itemType: 0x200);
        Reducer.OnCreateObject(_r.H.R.Context, basis with { Weenie = basis.Weenie with { WeenieClassId = 21, ObjectDescriptionFlags = WorldObjectTable.CorpseFlag } }, isUpdate: false);
        At(300, () => Rots(corpse)); // WorldObject_Decay.cs 18
    }

    private void Rots(Corpse corpse)
    {
        if (!_corpses.Remove(corpse.Guid))
        {
            return;
        }

        if (_open == corpse.Guid)
        {
            Close();
        }

        Reducer.OnDeleteObject(_r.H.R.Context, new DeleteObjectMsg(corpse.Guid, 1));
    }

    private void UseCorpse(Corpse corpse)
    {
        // the server walks him to it
        var way = corpse.At - Here.Origin;
        var metres = Math.Max(0, way.Length() - 1);
        if (metres > 0)
        {
            Walk(Here.Origin + (way * (float)(metres / way.Length())));
        }

        At(metres / RunMetresASecond, () =>
        {
            if (!_corpses.ContainsKey(corpse.Guid))
            {
                _r.UseDone();
                return;
            }

            if (_open != 0)
            {
                Close();
            }

            _open = corpse.Guid;
            _r.Server((p, s) => AceM3Writers.ViewContents(p, s, corpse.Guid, [.. corpse.Items.Select(i => (i.Guid, 0u))]));
            _r.UseDone();
            foreach (var item in corpse.Items)
            {
                var basis = ReducerHarness.Create(item.Guid, ReducerHarness.Stamps(), null, name: item.Name, itemType: item.Type);
                var weenie = basis.Weenie with { Header = WeenieHeaderFlags.Value | WeenieHeaderFlags.Burden | WeenieHeaderFlags.Container, WeenieClassId = item.Wcid, ContainerId = corpse.Guid, Value = item.Value, Burden = item.Burden };
                if (_treasures.TryGetValue(item.Guid, out var found))
                {
                    weenie = weenie with { Header = weenie.Header | WeenieHeaderFlags.ValidLocations, ValidLocations = (uint)found.Valid };
                }

                Reducer.OnCreateObject(_r.H.R.Context, basis with { Weenie = weenie }, isUpdate: false);
            }
        });
    }

    private void Close()
    {
        Reducer.OnCloseGroundContainer(_r.H.R.Context, Event(0x0052), new CloseGroundContainerEvent(_open));
        _open = 0;
    }

    private void PickUp(Corpse from, uint item, uint into)
    {
        _reaching = false;
        if (_open != from.Guid)
        {
            _r.Server((p, s) => AceM3Writers.InventoryServerSaysFailed(p, s, item, 0));
            return;
        }

        from.Items.RemoveAll(i => i.Guid == item);
        _r.Server((p, s) => AceM3Writers.PutObjInContainer(p, s, item, into, 0, 0));
        if (_treasures.Remove(item, out var found))
        {
            _hands.Takes(item, found);
        }
    }

    // ---- the healing kit (Healer.cs 46-171) and the way home (Player_Location.cs HandleActionTeleToLifestone)
    private void UseKit(uint kit)
    {
        if (Busy)
        {
            TooBusy++;
            _r.UseDone(YoureTooBusy);
            return;
        }

        var seconds = RemedyTimes.Kit(Mode);
        _busyUntil = Now + seconds;
        At(seconds, () =>
        {
            KitsUsed++;
            var uses = --_kits[kit];
            if (_bought.Contains(kit) && State.Objects.TryGet(kit, out var from))
            {
                Used[from.Weenie.WeenieClassId] = Used.GetValueOrDefault(from.Weenie.WeenieClassId) + 1;
            }

            _ = RecoveryRules.ReadHealingSkill(State.Self.Qualities, out var healing, out _);
            var heal = (uint)Math.Min(Math.Min(Most(MageTemplate.MaxHealth) - _caster.Health, _caster.Stamina * 5), Math.Round(healing * (KitsUsed % 2 == 0 ? 0.25 : 0.4))); // the roll is 0.2 to 0.5
            Stamina(-(int)Math.Round(heal / 5.0));
            Health((int)heal);
            _r.H.ServerMessage($"You heal yourself for {heal} Health points. Your Handy Healing Kit {(uses > 0 ? $"has {uses} {(uses == 1 ? "use" : "uses")} left" : "is used up")}.", 0);
            _r.Raw(AceM3Writers.PublicUpdatePropertyInt((byte)KitsUsed, kit, 92, uses));
            if (uses == 0)
            {
                _hands.Lose(kit);
                _kits.Remove(kit);
            }

            _r.UseDone();
        });
    }

    /// <summary>What he buys of the healer heals him. Off, it lies in his pack as the rig's shops hand a ware over, and the server says nothing of it.</summary>
    public bool HealerWares
    {
        set => _w.Trip.Shops.AfterBuy = value ? Unpack : null;
    }

    /// <summary>What a buy of the healer left in the pack, as the server describes it: kits do not stack, and both say what they give (HealerCatalog's wares, whose SELECT healers.json cites).</summary>
    private void Unpack(uint wcid)
    {
        if (HealerCatalog.Default.Ware(wcid) is not { } ware)
        {
            return;
        }

        foreach (var (guid, item, _) in SaleVerdict.Read(State).Where(i => i.Item.Weenie.WeenieClassId == wcid && !_hands.Owns(i.Guid)).ToList())
        {
            var count = State.Self.Inventory.TryGetStack(guid, out var size, out _) ? (int)size : item.Weenie.StackSize ?? 1;
            _w.Trip.Vendor.Remove(guid);
            var kit = ware.Kind == RemedyKind.Kit;
            var ints = new Dictionary<uint, int> { [89] = ware.Kind == RemedyKind.Stamina ? Remedies.Stamina : Remedies.Health, [90] = ware.Boost };
            for (var n = 0; n < (kit ? count : 1); n++)
            {
                var stack = kit ? 1 : count;
                var one = new HandItem(ware.Name, wcid, kit ? 0x80u : 0x20u, 0, (uint)(ware.Burden * stack)) { Stack = (ushort)stack, Value = (uint)(ware.Value * stack), Flags = kit ? Remedies.HealerFlag : Remedies.FoodFlag, Ints = ints };
                if (kit)
                {
                    (ints[91], ints[92]) = (ware.Uses, ware.Uses);
                    var bought = _hands.Give(one);
                    _bought.Add(bought);
                    _kits[bought] = ware.Uses;
                }
                else
                {
                    _drinks[_hands.Give(one)] = (ware, count);
                }
            }
        }
    }

    // ---- a drink (Food.cs 60-120)
    private void Drink(uint drink)
    {
        if (Busy)
        {
            TooBusy++;
            _r.UseDone(YoureTooBusy);
            return;
        }

        var (effect, whole) = RemedyTimes.Drink(Mode);
        _busyUntil = Now + whole;
        At(effect, () =>
        {
            var (ware, left) = _drinks[drink];
            Used[ware.Wcid] = Used.GetValueOrDefault(ware.Wcid) + 1;
            if (ware.Kind == RemedyKind.Stamina)
            {
                Stamina(ware.Boost);
            }
            else
            {
                Health((int)Math.Min(ware.Boost, Most(MageTemplate.MaxHealth) - _caster.Health));
            }

            if (--left == 0)
            {
                _drinks.Remove(drink);
                _hands.Lose(drink);
            }
            else
            {
                _drinks[drink] = (ware, left);
                _r.Raw(AceM3Writers.SetStackSize((byte)left, drink, (uint)left, (uint)(ware.Value * left)));
            }
        });
        At(whole, () => _r.UseDone());
    }

    private void GoHome()
    {
        if (Busy)
        {
            TooBusy++;
            _r.WeenieError(YoureTooBusy);
            return;
        }

        _busyUntil = Now + RemedyTimes.Lifestone;
        _caster.SetVitals(_caster.Mana / 2, _caster.Stamina);
        At(RemedyTimes.Lifestone, () => StandAt(Standing(Ground.Home.LifestoneCell, Ground.Home.LifestonePoint)));
    }

    // ---- his vitals (Creature_Vitals.cs VitalHeartBeat, GetStanceMod)
    private uint Most(uint vital) => State.Self.Qualities.TryGetVitalLevels(vital, out _, out var most) ? most : throw new InvalidOperationException("no maximum of vital " + vital);

    private void Health(int change) => _caster.SetHealth((uint)Math.Clamp(_caster.Health + change, 0, Most(MageTemplate.MaxHealth)));

    private void Stamina(int change) => _caster.SetVitals(_caster.Mana, (uint)Math.Clamp(_caster.Stamina + change, 0, Most(MageTemplate.MaxStamina)));

    private void Heartbeat()
    {
        if (Now < _beatAt)
        {
            return;
        }

        _beatAt += HeartbeatSeconds;
        _posture.Lies &= Mode is 0 or CombatModes.NonCombat && !_moved; // a stance and a step both put him on his feet
        var stance = Mode is not (0 or CombatModes.NonCombat) || _moved ? 0.5 : _posture.Lies ? 3 : 1;
        var round = Now < _roundUntil ? 2.15 : 1; // Regeneration and Rejuvenation VII of the bot's round
        Span<double> back = [HealthRate * stance * round, StaminaRate * stance * round, ManaRate];
        Span<int> whole = stackalloc int[3];
        for (var i = 0; i < 3; i++)
        {
            _partial[i] += back[i];
            whole[i] = (int)_partial[i];
            _partial[i] -= whole[i];
        }

        Health(whole[0]);
        _caster.SetVitals(Math.Min(Most(MageTemplate.MaxMana), _caster.Mana + (uint)whole[2]), Math.Min(Most(MageTemplate.MaxStamina), _caster.Stamina + (uint)whole[1]));
    }

    /// <summary>His burden is what he holds, together (<c>Container.EncumbranceVal</c>).</summary>
    private void Weigh()
    {
        var held = State.Self.Inventory;
        var burden = held.Carried.Select(i => i.Guid).Concat(held.Equipped.Select(e => e.Guid)).Sum(guid => State.Objects.TryGet(guid, out var o) ? o.Weenie.Burden ?? 0 : 0);
        if (burden != held.Burden)
        {
            Private(PrivateUpdateKind.PropertyInt, PlayerInventory.EncumbranceProperty, burden);
        }
    }

    private void Walk(Vector3 to)
    {
        _moved = true;
        _w.Trip.Vendor.StandAt(Here.CellId, to);
    }

    // ---- experience (Player_Xp.cs)
    private void Private(PrivateUpdateKind kind, uint key, long value = 0, AttributeDesc attribute = default, VitalDesc vital = default, SkillDesc skill = default)
    {
        var sequence = _private[(kind, key)] = (byte)(_private.GetValueOrDefault((kind, key)) + 1);
        Reducer.OnPrivateUpdate(_r.H.R.Context, new PrivateUpdateMsg(kind, sequence, key, value, attribute, vital, skill));
    }

    private void Earn(long experience)
    {
        var q = State.Self.Qualities;
        Private(PrivateUpdateKind.PropertyInt64, PlayerQualities.TotalExperienceProperty, q.TotalExperience + experience);
        Private(PrivateUpdateKind.PropertyInt64, PlayerQualities.AvailableExperienceProperty, q.AvailableExperience + experience);
        var levels = _view.XpTable!.CharacterLevelXpList;
        while (q.Level + 1 < levels.Count && (ulong)q.TotalExperience >= levels[q.Level + 1])
        {
            _w.Level(q.Level + 1);
        }
    }

    private void Raise(FakeSendKind kind, uint id, uint experience)
    {
        var (q, table) = (State.Self.Qualities, _view.XpTable!);
        Private(PrivateUpdateKind.PropertyInt64, PlayerQualities.AvailableExperienceProperty, q.AvailableExperience - experience);
        switch (kind)
        {
            case FakeSendKind.RaiseAttribute:
                var a = q.Attributes[id];
                Private(PrivateUpdateKind.Attribute, id, attribute: a with { Experience = a.Experience + experience, Ranks = Ranks(table.AttributeXpList, a.Experience + experience) });
                break;
            case FakeSendKind.RaiseVital:
                var v = q.Vitals[id];
                Private(PrivateUpdateKind.Vital, id, vital: v with { Experience = v.Experience + experience, Ranks = Ranks(table.VitalXpList, v.Experience + experience) });
                break;
            default:
                var k = q.Skills[id];
                Private(PrivateUpdateKind.Skill, id, skill: k with { Experience = k.Experience + experience, Ranks = (ushort)Ranks(k.AdvancementClass >= 3 ? table.SpecializedSkillXpList : table.TrainedSkillXpList, k.Experience + experience) });
                break;
        }

        static uint Ranks(IReadOnlyList<uint> list, uint spent)
        {
            var ranks = 0;
            while (ranks + 1 < list.Count && list[ranks + 1] <= spent)
            {
                ranks++;
            }

            return (uint)ranks;
        }
    }

    private sealed class Creature(uint guid, string name, Vector3 at)
    {
        public uint Guid => guid;

        public string Name => name;

        public Vector3 At { get; set; } = at;

        public Vector3 Goal { get; set; }

        public int Health { get; set; } = CreatureHealth;

        public int Attacks { get; set; }

        public double NextAttack { get; set; }

        /// <summary>When it went away; not a number before.</summary>
        public double Left { get; set; } = double.NaN;

        public bool Leaves { get; init; }

        public bool Asleep { get; set; }

        /// <summary>The server's last word on it is that it moves to him.</summary>
        public bool Chasing { get; set; }

        public bool Dead { get; set; }
    }

    private sealed class Corpse(uint guid, Vector3 at)
    {
        public uint Guid => guid;

        public Vector3 At => at;

        public List<(uint Guid, string Name, uint Wcid, uint Type, uint Value, ushort Burden)> Items { get; } = [];
    }
}
