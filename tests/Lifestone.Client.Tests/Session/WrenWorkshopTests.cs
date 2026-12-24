using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Tests.Session.Journey;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session;

// WrenOffice is shared by the host process.
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class WrenOfficeCollection
{
    public const string Name = "Wren workshop records";
}

[Collection(WrenOfficeCollection.Name)]
public sealed class WrenWorkshopTests : IDisposable
{
    // ACE RecipeManager, Craft broadcast in one-window.log at 2026-12-23 15:59:19.602 UTC.
    private const string Failure = "Wren the Blurry fails to apply the Peridot Salvage (workmanship 6.93) to the Gold Scalemail Bracers. The target is destroyed.";
    private readonly Records _desk = new();

    private sealed class Records : IWrenOfficeStorage
    {
        private readonly Dictionary<string, string> _values = [];
        public bool HasRun => true;
        public bool Exists(string key) => _values.ContainsKey(key);
        public string? Read(string key) => _values.GetValueOrDefault(key);
        public void Publish(string key, string value) => _values[key] = value;
    }

    public WrenWorkshopTests() => WrenOffice.Supply(_desk);
    public void Dispose() => WrenOffice.Supply(null);

    [Theory]
    [InlineData("Peridot", 0x400)]
    [InlineData("Foolproof Peridot", 0x400)]
    [InlineData("Red Garnet", 0x200)]
    public void History_survives_resume_and_needs_evidence_of_the_right_imbue(string material, int effect)
    {
        var roll = new WrenHistory.Roll(DateTimeOffset.UnixEpoch, 101, "Item", 6, material, 7.05f, 414, 0.32, "unconfirmed");
        Assert.True(WrenHistory.Begin(1, roll));
        WrenOffice.Supply(null);
        WrenOffice.Supply(_desk);
        Assert.False(WrenHistory.Begin(1, roll));
        Assert.Empty(WrenHistory.Read(2)!);
        WrenHistory.Resolve(1, 101, false, SelfEquipTests.Appraised(102, new() { [179] = effect }));
        WrenHistory.Resolve(1, 101, false, SelfEquipTests.Appraised(101, new() { [179] = 0 }));
        Assert.Equal(roll, Assert.Single(WrenHistory.Read(1)!));
        WrenHistory.Resolve(1, 101, false, SelfEquipTests.Appraised(101, new() { [179] = effect }));
        WrenHistory.Resolve(1, 101, true);
        Assert.True(WrenHistory.Begin(1, roll with { Target = 102 }));
        WrenHistory.Resolve(1, 102, true);
        Assert.Equal(["success", "destroyed"], WrenHistory.Read(1)!.Select(r => r.Outcome));
        using var stream = new MemoryStream();
        using (var writer = new System.Text.Json.Utf8JsonWriter(stream)) WrenHistory.WriteStatus(writer, 1);
        using var doc = System.Text.Json.JsonDocument.Parse(stream.ToArray());
        var first = doc.RootElement[0];
        Assert.Equal(414, first.GetProperty("skill").GetInt32());
        Assert.Equal(0.32, first.GetProperty("chance").GetDouble());
        Assert.Equal(7.05f, first.GetProperty("bag_work").GetSingle());
    }

    [Fact]
    public void An_unreadable_history_is_preserved()
    {
        _desk.Publish("tinkers-1", "{");
        Assert.False(WrenHistory.Begin(1, new(DateTimeOffset.UnixEpoch, 101, "Helm", 6, "Peridot", 7, 415, 0.32, "unconfirmed")));
        Assert.Equal("{", _desk.Read("tinkers-1"));
    }

    [Fact]
    public void Armor_orders_use_expected_improvement_and_skip_unavailable_targets()
    {
        static GearKeepPiece Spare(uint id, int work, double gain) => new(
            new OwnedArmour(new GearCandidate(id, "helm", VendorRig.ArmorType, 1, 1, 1, null), ArmourPlace.Pack),
            true, GearKeepReason.Spare, id, "", GearLetGo.Spare, 1, "spare") { Peridot = new("now", gain, work) };
        var easy = Spare(1, 4, 5);
        var hard = Spare(2, 10, 10);
        GearKeepPiece[] pool = [hard, easy, Spare(3, 2, 100) with { Peridot = null }, Spare(4, 1, 0)];
        Assert.Equal(1u, WrenWorkshop.BestSpare(pool, "spare 369 7.05", _ => true, null));
        Assert.Equal(2u, WrenWorkshop.BestSpare(pool, "spare 550 7.05", _ => true, null));
        Assert.Equal(1u, WrenWorkshop.BestSpare(pool, "spare 550 7.05", p => p.Guid != 2, null));
        Assert.Equal(0u, WrenWorkshop.BestSpare(pool, "spare 369 0", _ => true, null));
        Assert.Equal(0u, WrenWorkshop.BestSpare(pool, "spare", _ => true, null));
        Assert.Equal(0u, WrenWorkshop.BestSpare(pool, "spare 369 7", _ => false, null));
    }

    [Fact]
    public void The_roll_must_match_Wren_and_both_items_must_be_gone()
    {
        var log = new ChatLog();
        var failure = new ChatLine(0, ChatKind.System, 0x18, null, 0, Failure);
        log.Add(failure);
        var mark = log.Total;
        log.Add(failure with { Text = Failure.Replace("Wren the Blurry", "Another crafter", StringComparison.Ordinal) });
        log.Add(failure with { Kind = ChatKind.Tell, Sender = "Another crafter" });
        log.Add(failure with { Text = "Wren the Blurry successfully applies the Peridot Salvage to the Gold Scalemail Bracers." });
        Assert.False(WrenWorkshop.ConfirmedLoss(log, mark, false, false));
        log.Add(failure);
        Assert.False(WrenWorkshop.ConfirmedLoss(log, mark, true, false));
        Assert.False(WrenWorkshop.ConfirmedLoss(log, mark, false, true));
        Assert.True(WrenWorkshop.ConfirmedLoss(log, mark, false, false));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Only_the_original_visit_waits_and_a_loss_releases_it_at_the_next_poll(bool lossConfirmed)
    {
        var rig = new VendorRig();
        var session = new J3aView(rig.R);
        var id = rig.NextGuid();
        const string name = "Scalemail Bracers";
        rig.Own(id, name, VendorRig.ArmorType, 1);
        rig.R.Server((p, s) => AceVendorWriters.IdentifyResponse(p, s, id,
            new AceAppraisal { Success = true, Ints = new Dictionary<uint, int> { [AppraisalIds.ArmorLevel] = 20, [AppraisalIds.Workmanship] = 5 } }));
        rig.Tick();
        var piece = new OwnedArmour(new GearCandidate(id, name, VendorRig.ArmorType, 1, 1, 1, null), ArmourPlace.Pack);
        GearKeepMemory.For(rig.State).Plan = new GearKeepPlan(
            [new GearKeepPiece(piece, true, GearKeepReason.Spare, 1, "", GearLetGo.Worth, 1, "spare") { Peridot = new("now", 2, 5) }], "", [], report: false);
        _desk.Publish("offer", "spare 369 7.05");
        using var visit = WrenWorkshop.Service(session, VendorRig.Thelnoth, true).GetEnumerator();
        Assert.True(visit.MoveNext());
        Assert.Equal(ActionKind.Give, visit.Current?.Kind);
        var job = FormattableString.Invariant($"{VendorRig.Player} {id} spare");
        Assert.Equal(job, _desk.Read("job"));
        rig.Remove(id);
        rig.Tick();
        Assert.True(visit.MoveNext());
        Assert.Null(visit.Current);
        if (lossConfirmed) _desk.Publish("lost", job);
        rig.Tick(lossConfirmed ? 1.1 : 101);
        Assert.False(visit.MoveNext());
        Assert.Equal(lossConfirmed ? "" : job, _desk.Read("job"));
        using var next = WrenWorkshop.Service(session, VendorRig.Thelnoth, true).GetEnumerator();
        Assert.False(next.MoveNext());
    }

    [Theory]
    [InlineData("spare")]
    [InlineData("fire")]
    public void A_missing_item_never_restarts_the_wait_or_replays_the_attempt(string kind)
    {
        var rig = new VendorRig();
        var session = new J3aView(rig.R);
        var job = FormattableString.Invariant($"{VendorRig.Player} 101 {kind}");
        var attempt = WrenCasters.Attempt(VendorRig.Player, 101);
        _desk.Publish("job", job);
        _desk.Publish(attempt, "started");
        _desk.Publish("lost", FormattableString.Invariant($"{VendorRig.Player} 102 {kind}"));
        using var unresolved = WrenWorkshop.Service(session, 2, true).GetEnumerator();
        Assert.False(unresolved.MoveNext());
        Assert.Equal(job, _desk.Read("job"));

        _desk.Publish("lost", job);
        using var resolved = WrenWorkshop.Service(session, 2, true).GetEnumerator();
        Assert.False(resolved.MoveNext());
        Assert.Equal("", _desk.Read("job"));
        Assert.Equal("started", _desk.Read(attempt));
    }

    [Fact]
    public void A_late_return_is_still_inspected_on_the_next_visit()
    {
        var rig = new VendorRig();
        var session = new J3aView(rig.R);
        var item = rig.NextGuid();
        _desk.Publish("job", FormattableString.Invariant($"{VendorRig.Player} {item} armor-return"));
        using var pending = WrenWorkshop.Service(session, 2, true).GetEnumerator();
        Assert.False(pending.MoveNext());
        rig.Own(item, "Scalemail Bracers", VendorRig.ArmorType, 1);
        rig.Tick();
        using var visit = WrenWorkshop.Service(session, 2, true).GetEnumerator();
        Assert.True(visit.MoveNext());
        Assert.Equal(ActionKind.Identify, visit.Current?.Kind);
        Assert.False(visit.MoveNext());
        Assert.Equal("", _desk.Read("job"));
    }
}
