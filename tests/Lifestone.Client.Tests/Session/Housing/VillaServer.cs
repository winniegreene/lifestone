using System.Collections.Immutable;
using System.Globalization;
using System.Numerics;
using Lifestone.Client.Session.Actions.Trackers;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Journey;
using Lifestone.Data.Magic;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.Session.Housing;

/// <summary>
/// The server's side of the listed villas for one player, sent through the reducer as ACE answers. Every villa's guardian, house portal and chests stand in the object table together, so a station that takes the wrong villa's is seen
/// doing it. A guardian's Use opens its window with the owner's name, a purchase and a rent take the placed stacks, the house recall lands at the guardian of <see cref="Mine"/>, and a house portal lets only its owner in.
/// </summary>
internal class VillaServer
{
    private const string Me = "the player";

    private readonly Dictionary<uint, string> _owners = [];
    private readonly HashSet<uint> _rentPaid = [];
    private readonly Dictionary<uint, HashSet<uint>> _inChest = [];
    private readonly HashSet<uint> _packs = [];
    private uint _event = 100;
    private int _seen;

    /// <summary>The villas around <paramref name="rig"/>'s player, who owns <paramref name="mine"/> (null: none); the server has said nothing of a house yet.</summary>
    public VillaServer(VendorRig rig, VillaHouse? mine = null)
    {
        Rig = rig;
        Shops = new ScriptedShop(rig) { AnswersIdentify = true };
        RentTime = rig.H.R.Clock.Time.GetUtcNow().AddSeconds(-OwnedHouse.RentPeriodSeconds);
        foreach (var house in VillaFacts.Houses)
        {
            Place(house.Guardian, 3f);
            Place(house.HousePortal, 1f);
            foreach (var chest in house.Chests)
            {
                Place(chest, 1f);
                _inChest[chest.Guid] = [];
            }
        }

        Mine = mine;
        if (mine is not null)
        {
            _owners[mine.Guardian.Guid] = Me;
        }

        rig.Tick();
    }

    public VendorRig Rig { get; }

    public ScriptedShop Shops { get; }

    /// <summary>The villa the player owns, or null.</summary>
    public VillaHouse? Mine { get; private set; }

    /// <summary>The house the server's HouseData names in place of <see cref="Mine"/> (null: the owned one).</summary>
    public VillaHouse? Named { get; set; }

    /// <summary>True when the server refuses every move into the player's main pack.</summary>
    public bool RefuseEmptying { get; set; }

    /// <summary>When the owned villa's rent period began: a whole period ago, so the rent is due now.</summary>
    public DateTimeOffset RentTime { get; set; }

    /// <summary>The travels of the last <see cref="Run"/>.</summary>
    public LogisticsStationTests.TripTravel? Travel { get; private set; }

    /// <summary>The things the player used, in order.</summary>
    public IReadOnlyList<uint> Used => [.. Rig.H.Net.Of(FakeSendKind.Use).Select(s => s.Guid)];

    public IEnumerable<string> Lines => Rig.H.Log.Entries.Select(e => e.Message);

    /// <summary>Villa <paramref name="house"/> belongs to <paramref name="name"/>; null: to nobody.</summary>
    public void OwnedBy(VillaHouse house, string? name)
    {
        if (name is null)
        {
            _owners.Remove(house.Guardian.Guid);
        }
        else
        {
            _owners[house.Guardian.Guid] = name;
        }
    }

    /// <summary>True when the current rent of <paramref name="house"/> was paid here, by whoever paid it: ACE lets anyone pay an owned house's.</summary>
    public bool RentPaid(VillaHouse house) => _rentPaid.Contains(house.Guardian.Guid);

    /// <summary>Money in trade notes of the largest kind, writs and lockpicks into the packs.</summary>
    public void Give(HousePrice price)
    {
        var note = PurseNotes.All.MaxBy(n => n.Value)!;
        if (price.Pyreals > 0)
        {
            var notes = (price.Pyreals + note.Value - 1) / note.Value;
            Give(note.Name, note.Wcid, VendorStock.PromissoryNoteType, (uint)(notes * note.Value), (ushort)notes);
        }

        if (price.Writs > 0)
        {
            Give("Writ of Refuge", VillaFacts.WritWcid, 0x80, 1, (ushort)price.Writs);
        }

        if (price.Lockpicks > 0)
        {
            Give("Crude Lockpick", VillaFacts.LockpickWcid, 0x800, 1, (ushort)price.Lockpicks);
        }
    }

    private void Give(string name, uint wcid, uint itemType, uint value, ushort count)
    {
        var guid = Rig.NextGuid();
        Rig.Arrive(guid, name, wcid, itemType, value, count);
        Rig.Put(guid);
    }

    /// <summary>An item in <paramref name="chest"/>, with its burden and stack.</summary>
    public void InChest(PlacedThing chest, uint guid, string name, uint wcid, int burden, ushort stack, uint itemType = 0x80)
    {
        var basis = ReducerHarness.Create(guid, ReducerHarness.Stamps(), null, name: name, itemType: itemType);
        Rig.H.R.Reducer.OnCreateObject(
            Rig.H.R.Context,
            basis with { Weenie = basis.Weenie with { Header = WeenieHeaderFlags.Container | WeenieHeaderFlags.Burden | WeenieHeaderFlags.StackSize, WeenieClassId = wcid, ContainerId = chest.Guid, Burden = (ushort)burden, StackSize = stack } },
            isUpdate: false);
        _inChest[chest.Guid].Add(guid);
    }

    /// <summary>A pack with <paramref name="items"/> in it, held by the player or by a chest.</summary>
    public void Pack(uint id, uint owner, params uint[] items)
    {
        _packs.Add(id);
        _inChest[id] = [.. items];
        var basis = ReducerHarness.Create(id, ReducerHarness.Stamps(), null, name: "Pack", itemType: PackSwap.ContainerType);
        Rig.H.R.Reducer.OnCreateObject(
            Rig.H.R.Context,
            basis with { Weenie = basis.Weenie with { WeenieClassId = PackSwap.PackWcid, ContainerId = owner, ItemsCapacity = PackLayout.SidePackCapacity } },
            isUpdate: false);
        if (owner == VendorRig.Player)
        {
            Rig.Put(id, containerType: 1);
            View(id);
        }
        else
        {
            _inChest[owner].Add(id);
        }

        foreach (var item in items)
        {
            var content = ReducerHarness.Create(item, ReducerHarness.Stamps(), null, name: "Ring", itemType: 8);
            Rig.H.R.Reducer.OnCreateObject(Rig.H.R.Context, content with { Weenie = content.Weenie with { WeenieClassId = 9999, ContainerId = id } }, isUpdate: false);
        }

        Rig.Tick();
    }

    /// <summary>What <paramref name="chest"/> holds now.</summary>
    public IReadOnlyCollection<uint> Holds(PlacedThing chest) => _inChest[chest.Guid];

    /// <summary>The answer to a HouseQuery: the owned villa's HouseData, or the HouseStatus of an account that owns none.</summary>
    public void TellHouse()
    {
        if (Mine is not { } mine)
        {
            Rig.H.R.Reducer.OnHouseStatus(Rig.H.R.Context, Header(GameEventTypes.HouseStatus), new HouseStatusEvent(HouseStatusEvent.NoHouse));
            return;
        }

        var object_ = (Named ?? mine).House;
        var since = (uint)RentTime.ToUnixTimeSeconds();
        Rig.H.R.Reducer.OnHouseData(
            Rig.H.R.Context,
            Header(GameEventTypes.HouseData),
            new HouseDataMsg(since, since, (uint)HouseType.Villa, false, Price(paid: true), Rent(mine.Guardian.Guid), new AcPosition(object_.Cell, object_.Point, Quaternion.Identity)));
    }

    /// <summary>Answers what was sent since the last call.</summary>
    public void Pump()
    {
        Shops.Pump();
        var sends = Rig.H.Net.Sends;
        for (; _seen < sends.Count; _seen++)
        {
            var send = sends[_seen];
            switch (send.Kind)
            {
                case FakeSendKind.HouseQuery:
                    TellHouse();
                    break;
                case FakeSendKind.TeleToHouse when Mine is { } mine:
                    Teleport(mine.Guardian.Cell, mine.Guardian.Point);
                    break;
                case FakeSendKind.LoginComplete:
                    Rig.Present();
                    break;
                case FakeSendKind.Use when _inChest.TryGetValue(send.Guid, out var contents):
                    View(send.Guid);
                    foreach (var pack in contents.Where(_packs.Contains))
                    {
                        View(pack);
                    }

                    Rig.UseDone();
                    break;
                case FakeSendKind.Use when VillaFacts.Houses.FirstOrDefault(h => h.Guardian.Guid == send.Guid) is not null:
                    Open(send.Guid);
                    Rig.UseDone();
                    break;
                case FakeSendKind.Use when VillaFacts.Houses.FirstOrDefault(h => h.HousePortal.Guid == send.Guid) is { } behind:
                    Rig.UseDone();
                    if (behind == Mine)
                    {
                        Teleport(behind.BasementArrival.Cell, behind.BasementArrival.Point);
                    }

                    break;
                case FakeSendKind.BuyHouse when Mine is null && !_owners.ContainsKey(send.Guid):
                    Mine = VillaFacts.Houses.Single(h => h.Guardian.Guid == send.Guid);
                    _owners[send.Guid] = Me;
                    Take(send.Items!);
                    Rig.H.ServerMessage(HousePaymentTracker.BoughtLine);
                    TellHouse();
                    break;
                case FakeSendKind.RentHouse when _owners.ContainsKey(send.Guid) && _rentPaid.Add(send.Guid):
                    Take(send.Items!);
                    Open(send.Guid);
                    TellHouse();
                    Rig.H.ServerMessage(HousePaymentTracker.RentPaidLine);
                    break;
                case FakeSendKind.PutItemInContainer:
                    var to = uint.Parse(send.Target!, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    if (RefuseEmptying && to == VendorRig.Player)
                    {
                        Rig.ItemRefusal(send.Guid);
                        break;
                    }

                    Move(send.Guid, to);
                    break;
                case FakeSendKind.NoLongerViewingContents:
                    Rig.H.R.Reducer.OnCloseGroundContainer(Rig.H.R.Context, Header(GameEventTypes.CloseGroundContainer), new CloseGroundContainerEvent(send.Guid));
                    break;
            }
        }
    }

    /// <summary>Runs <paramref name="station"/> to its end over this server, each travel put at its destination at once.</summary>
    public ScenarioStatus Run(IStation station)
    {
        Travel = new LogisticsStationTests.TripTravel(Rig);
        return new J3aStationRig(Rig.R).Run(station.Start(Context()), 300, pump: Pump);
    }

    /// <summary>What a station is started with, on the travels of the last <see cref="Run"/>.</summary>
    public JourneyContext Context() => new() { Character = "Qwinnie", Account = "qwinnie", Log = Rig.H.Log, Travel = Travel ??= new LogisticsStationTests.TripTravel(Rig), Spells = new Dictionary<uint, SpellInfo>() };

    public int LineOf(string part) => Lines.ToList().FindIndex(l => l.Contains(part, StringComparison.Ordinal));

    private void Place(PlacedThing thing, float useRadius) => Rig.PlaceAt(thing.Guid, thing.Name, thing.Cell, thing.Point, useRadius, thing.Wcid);

    private GameEventHeader Header(uint type) => new(VendorRig.Player, ++_event, type);

    private void Teleport(uint cell, Vector3 at)
    {
        Rig.TeleportHidden(cell, at);
        Rig.Api.LoginComplete(); // the client's own answer to the arrival; the server shows the player after it
    }

    private void Open(uint guardian)
    {
        var owner = _owners.GetValueOrDefault(guardian);
        var house = VillaFacts.Houses.Single(h => h.Guardian.Guid == guardian);
        Rig.H.R.Reducer.OnHouseProfile(
            Rig.H.R.Context,
            Header(GameEventTypes.HouseProfile),
            new HouseProfileMsg(guardian, house.HouseId, owner is null ? 0u : 0x50000099, HouseProfileMsg.ActiveFlag, VillaFacts.MinLevel, -1, -1, -1, false, (uint)HouseType.Villa, owner ?? string.Empty, Price(owner is not null), Rent(guardian)));
    }

    private void Take(IReadOnlyList<(uint item, uint amount)> items)
    {
        foreach (var (item, _) in items)
        {
            Rig.Remove(item);
        }
    }

    private void Move(uint item, uint to)
    {
        foreach (var (chest, held) in _inChest)
        {
            if (chest == to)
            {
                held.Add(item);
            }
            else
            {
                held.Remove(item);
            }
        }

        Rig.Put(item, to, _packs.Contains(item) ? 1u : 0u);
    }

    private void View(uint id) =>
        Rig.H.R.Reducer.OnViewContents(Rig.H.R.Context, Header(GameEventTypes.ViewContents), new ViewContentsEvent(id, [.. _inChest[id].Select(g => new ViewContentsEntry(g, _packs.Contains(g) ? 1u : 0u))]));

    private static ImmutableArray<HousePayment> Price(bool paid) =>
    [
        Line((int)VillaFacts.PricePyreals, paid, HousePayment.PyrealWcid, "Pyreal", "Pyreals"),
        Line(VillaFacts.PriceWrits, paid, VillaFacts.WritWcid, "Writ of Refuge", "Writs of Refuge"),
        Line(VillaFacts.PriceLockpicks, paid, VillaFacts.LockpickWcid, "Crude Lockpick", "Crude Lockpicks"),
    ];

    private ImmutableArray<HousePayment> Rent(uint guardian) =>
    [
        Line((int)VillaFacts.RentPyreals, _rentPaid.Contains(guardian), HousePayment.PyrealWcid, "Pyreal", "Pyreals"),
        Line(VillaFacts.RentWrits, _rentPaid.Contains(guardian), VillaFacts.WritWcid, "Writ of Refuge", "Writs of Refuge"),
    ];

    private static HousePayment Line(int required, bool paid, uint wcid, string name, string plural) => new(required, paid ? required : 0, wcid, name, plural);
}
