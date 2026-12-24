using System.Collections.Immutable;
using Lifestone.Client.Session;
using Lifestone.Client.Session.Actions;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;
using Lifestone.Net.Diagnostics;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Vitals;

/// <summary>A man with kits and drinks and a scripted server, which answers an appraisal, a kit and a drink as ACE does and after the seconds ACE takes.</summary>
internal sealed class FieldHealRig
{
    public const uint Kit = 0x80000C01, Drink = 0x80000C11, SmallDrink = 0x80000C12, Tonic = 0x80000C13;

    private sealed record Item(uint Guid, string Name, bool IsKit, int Vital, int Boost, double Mod)
    {
        public int Left { get; set; }
    }

    private readonly Dictionary<uint, Item> _items = [];
    private readonly List<(double At, Action Act)> _due = [];
    private readonly Dictionary<uint, byte> _sequence = [];
    private readonly uint _max;
    private readonly int _mode;
    private int _seen;
    private uint _seq;

    public FieldHealRig(uint health, uint max, uint stamina = 60, ushort healingRanks = 20, int mode = CombatModes.Melee, WorldActionRig? world = null)
    {
        R = world ?? new WorldActionRig();
        (Health, _max, Stamina) = (health, max, stamina);
        Session = new View(R);
        R.H.State.Policy = CharacterPolicy.Of(new Lifestone.Client.Session.Autopilot.AutopilotSettings { PlaysAs = Lifestone.Client.Session.Autopilot.AutopilotPlaysAs.Fighter });
        (Ranks, _mode) = (healingRanks, mode);
    }

    public WorldActionRig R { get; }

    public IGameSessionView Session { get; }

    public uint Health { get; private set; }

    public uint Stamina { get; private set; }

    public ushort Ranks { get; }

    /// <summary>The rolls of the kits: a use lost for each false, in order; with none queued a use heals.</summary>
    public Queue<bool> Rolls { get; } = new();

    /// <summary>What a won roll heals.</summary>
    public uint Heals { get; init; } = 10;

    /// <summary>The answer to a kit or a drink instead of its use.</summary>
    public uint Refusal { get; set; }

    /// <summary>False when the server never answers an appraisal.</summary>
    public bool Appraises { get; init; } = true;

    public double Now => R.H.R.Clock.Now;

    public List<string> Used { get; } = [];

    public IEnumerable<string> Lines(string category) => R.H.Log.Entries.Where(e => e.Category == category).Select(e => e.Message);

    /// <summary>Puts a kit or a drink in his pack.</summary>
    public FieldHealRig Holds(uint guid, string name, bool kit, int boost, int left, double mod = 1, int vital = Remedies.Health)
    {
        _items[guid] = new Item(guid, name, kit, vital, boost, mod) { Left = left };
        return this;
    }

    /// <summary>Puts his things in the pack of a character that another rig has described.</summary>
    public void Pack()
    {
        Describe();
        foreach (var guid in _items.Keys)
        {
            R.Server((p, s) => AceM3Writers.PutObjInContainer(p, s, guid, p, 0, 0));
        }
    }

    private void Describe()
    {
        foreach (var item in _items.Values)
        {
            var basis = ReducerHarness.Create(item.Guid, ReducerHarness.Stamps(), null, name: item.Name);
            var weenie = basis.Weenie with
            {
                Header = WeenieHeaderFlags.Container,
                ContainerId = WorldActionRig.Player,
                ObjectDescriptionFlags = item.IsKit ? Remedies.HealerFlag : Remedies.FoodFlag,
                Structure = item.IsKit ? (ushort)item.Left : null,
                StackSize = item.IsKit ? null : (ushort)item.Left,
                WeenieClassId = 0x9000 + item.Guid % 0x100,
            };
            R.H.R.Reducer.OnCreateObject(R.H.R.Context, basis with { Weenie = weenie }, isUpdate: false);
        }
    }

    /// <summary>The server describes him and his pack.</summary>
    public FieldHealRig Enter()
    {
        Describe();
        var attributes = ImmutableArray.CreateBuilder<AttributeDesc>();
        foreach (var id in new[] { MageTemplate.Strength, MageTemplate.Endurance, MageTemplate.Quickness, MageTemplate.Coordination, MageTemplate.Focus, MageTemplate.Self })
        {
            attributes.Add(new AttributeDesc(id, 0, 100, 0));
        }

        R.H.R.Reducer.OnPlayerDescription(R.H.R.Context, new GameEventHeader(WorldActionRig.Player, 1, GameEventTypes.PlayerDescription), new PlayerDescriptionMsg
        {
            Attributes = attributes.ToImmutable(),
            Vitals =
            [
                new VitalDesc(MageTemplate.MaxHealth, 0, _max - 50, 0, Health),
                new VitalDesc(MageTemplate.MaxStamina, 0, 0, 0, Stamina),
                new VitalDesc(MageTemplate.MaxMana, 0, 0, 0, 10),
            ],
            Skills = [new SkillDesc(RecoveryRules.HealingSkillId, Ranks, 1, 2, 0, 0, 0, 0)],
            Inventory = [.. _items.Keys.Select(x => new ContentDesc(x, 0))],
            Equipped = [],
        });
        R.CombatModeIs(_mode); // a description of the player says nothing of the mode
        return this;
    }

    public void SetHealth(uint value) => Vital(2, Health = value);

    public void SetStamina(uint value) => Vital(4, Stamina = value);

    /// <summary>Runs the clock and the server for <paramref name="seconds"/>, asking <paramref name="step"/> each frame.</summary>
    public void Run(double seconds, Action step, double dt = 0.05)
    {
        for (var end = Now + seconds; Now < end - 1e-9;)
        {
            step();
            R.Tick(dt);
            Pump();
            R.Tick();
        }
    }

    public void Pump()
    {
        var sends = R.H.Net.Sends;
        while (_seen < sends.Count)
        {
            var send = sends[_seen++];
            if (send.Kind == FakeSendKind.Identify && Appraises && _items.TryGetValue(send.Guid, out var asked))
            {
                var ints = new Dictionary<uint, int> { [89] = asked.Vital, [90] = asked.Boost };
                R.Raw(AceVendorWriters.IdentifyResponse(WorldActionRig.Player, ++_seq, asked.Guid, new AceAppraisal { Success = true, Ints = ints, Floats = asked.IsKit ? new Dictionary<uint, double> { [100] = asked.Mod } : new Dictionary<uint, double>() }));
            }
            else if (send.Kind is FakeSendKind.UseWithTarget or FakeSendKind.Use && _items.TryGetValue(send.Guid, out var used))
            {
                if (Refusal != 0)
                {
                    R.UseDone(Refusal);
                    continue;
                }

                var mode = R.H.State.Self.Qualities.CombatMode;
                var (effect, whole) = used.IsKit ? (RemedyTimes.Kit(mode), RemedyTimes.Kit(mode)) : RemedyTimes.Drink(mode);
                _due.Add((Now + effect, () => Give(used)));
                _due.Add((Now + whole, () => R.UseDone()));
            }
        }

        foreach (var due in _due.Where(d => d.At <= Now).ToList())
        {
            _due.Remove(due);
            due.Act();
        }
    }

    private void Give(Item item)
    {
        Used.Add(item.Name);
        var before = item.Vital == Remedies.Stamina ? Stamina : Health;
        if (item.IsKit)
        {
            var left = --item.Left;
            var words = left > 0 ? $" Your {item.Name} has {left} use{(left == 1 ? string.Empty : "s")} left." : $" Your {item.Name} is used up.";
            if (Rolls.Count == 0 || Rolls.Dequeue())
            {
                Raise(item, Heals);
                R.H.ServerMessage($"You heal yourself for {(item.Vital == Remedies.Stamina ? Stamina : Health) - before} {(item.Vital == Remedies.Stamina ? "Stamina" : "Health")} points.{words}", 4);
            }
            else
            {
                R.H.ServerMessage($"You fail to heal yourself.{words}", 4);
            }

            R.Raw(left > 0 ? AceM3Writers.PublicUpdatePropertyInt((byte)++_seq, item.Guid, 92, left) : AceM3Writers.InventoryRemoveObject(item.Guid));
            return;
        }

        Raise(item, (uint)item.Boost);
        R.H.ServerMessage($"The {item.Name} restores {(item.Vital == Remedies.Stamina ? Stamina : Health) - before} points of your {(item.Vital == Remedies.Stamina ? "Stamina" : "Health")}.", 4);
        R.Raw(--item.Left > 0 ? AceM3Writers.SetStackSize((byte)++_seq, item.Guid, (uint)item.Left, 1) : AceM3Writers.InventoryRemoveObject(item.Guid));
    }

    private void Raise(Item item, uint by)
    {
        if (item.Vital == Remedies.Stamina)
        {
            SetStamina(Math.Min(100, Stamina + by));
        }
        else
        {
            SetHealth(Math.Min(_max, Health + by));
        }
    }

    private void Vital(uint key, uint current)
    {
        _sequence[key] = (byte)(_sequence.GetValueOrDefault(key) + 1);
        R.Raw(AceWireWriters.PrivateUpdateAttribute2ndLevel(_sequence[key], key, current));
    }

    private sealed class View(WorldActionRig rig) : IGameSessionView
    {
        public GameState State => rig.H.State;

        public IEventBus Events => rig.H.R.Bus;

        public IActionApi Actions => rig.Api;

        public PlayerTools Tools => rig.Api.Tools;

        public SessionClock Clock => rig.H.R.Clock;

        public ActionLog ActionLog => rig.H.ActionLog;

        public LinkStats Link => default;

        public LivePositions Live { get; set; } = LivePositions.ReportsOnly;
    }
}
