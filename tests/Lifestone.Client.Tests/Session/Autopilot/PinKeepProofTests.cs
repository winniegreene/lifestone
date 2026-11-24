using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Commands;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios.Journey;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The pins and keeps across a restart and the stops (docs/instructions.md section 4, "Pins and keeps", and section 5; section 16, S7), over the real dial, the real runner and its order book in memory: the book a first process wrote
/// gives a second process its pins and keeps, which her run reads at its first known state before its start audit's trip; a re-created character's book is set aside with its policy; and no stop takes the policy off the book,
/// so the next run reads it. Every guid, weenie and count is a test argument.
/// </summary>
public sealed class PinKeepProofTests(ITestOutputHelper output)
{
    /// <summary>The character the order book binds to: the scripted world's journey character (<c>LogisticsStationTests.Trip.Context</c>), which the rig names her.</summary>
    private const string Character = "BSD Mage";

    /// <summary>The weenie the keep names: a Black Garnet, trade goods the sale table sells when no keep names it (<see cref="PolicyReadTests"/>).</summary>
    private const uint KeptWcid = 2394;

    /// <summary>The keep's count: the test's own.</summary>
    private const int KeptHave = 3;

    /// <summary>The pinned piece's placeholder weenie class.</summary>
    private const uint PinnedWcid = 9_501;

    /// <summary>One process of the game: the scripted world, the real dial over it, and (once <see cref="Open"/>) the real runner over the order book.</summary>
    private sealed class Process
    {
        public Process(ITestOutputHelper output, Func<Lifestone.Client.Session.Grounds.StockLine, int>? held = null)
        {
            World = new ApWorld(Den, output, held) { Prime = Proven };
            View.State.Self.Name = Character;
            Logic = new AutopilotHostLogic(
                carry =>
                {
                    var scenario = new AutopilotScenario(carry.Remaining(Options), World.Factory, World.Context(), null, null, carry.Seed);
                    carry.Apply(scenario);
                    return scenario;
                },
                World.Trip.Context().Log,
                Options,
                World.Ground);
        }

        public ApWorld World { get; }

        public AutopilotOptions Options { get; } = new();

        public OrderPolicy Policy => Options.Policy;

        public AutopilotHostLogic Logic { get; }

        public CommandRunner Runner { get; private set; } = null!;

        public IGameSessionView View => World.Trip.View;

        public GameState State => World.Trip.Vendor.State;

        /// <summary>The runner over <paramref name="store"/>, as the host builds it at the process's start: the book is read at its construction.</summary>
        public CommandRunner Open(MemoryCheckpointStore store, long boot)
        {
            Runner = new CommandRunner(CommandRegistry.Default, new DialCommandTarget(Logic, () => View, person => { Logic.Toggle(View, person ? null : "steer"); return "pressed"; }, via => Logic.StopHere(View, via)), World.Trip.Context().Log, new OrderBookBinding(store, Character, boot));
            return Runner;
        }

        /// <summary>One frame of the world, the dial and the runner, as the play host runs them.</summary>
        public void Frame()
        {
            var t = World.Trip;
            t.Vendor.R.Tick(0.25);
            t.Shops.Pump();
            t.Xp.Pump();
            t.Vendor.R.Tick();
            Logic.Tick(View, World.Now);
            Runner.Tick();
        }

        public bool RunUntil(Func<bool> reached, int frames = 40000)
        {
            for (var i = 0; i < frames && !reached(); i++)
            {
                Frame();
            }

            return reached();
        }

        public bool Fighting => Logic.Scenario is { State: AutopilotState.Fight, CurrentRun: Lifestone.Client.Session.Scenarios.IStoppableFight { Kills: >= 1 } };

        public string[] PolicyLines => [.. World.Lines.Where(l => l.StartsWith("autopilot policy: ", StringComparison.Ordinal))];

        /// <summary>The bind and the den's portal tie proven this session, so the start audit asks neither (<see cref="PolicyReadTests"/>).</summary>
        private static void Proven(JourneyContext c)
        {
            c.Facts.LifestoneTied = true;
            c.Facts.SetPortalTie(Den, PortalTie.Tied);
        }
    }

    /// <summary>The dial of a process that only writes the book (the first process's runner, or the old character's): her guid and name, and the items she holds.</summary>
    private sealed class WriterDial(uint guid) : ICommandDial
    {
        public AutopilotMode Mode => AutopilotMode.Off;

        public bool PersonHold => false;

        public bool InterruptedByOrder => false;

        public bool KillSwitch => false;

        public AutopilotScenario? Scenario => null;

        public AutopilotTask Task => AutopilotTask.Job;

        public int Seats => 0;

        public double Now => 0;

        public DateTimeOffset Utc => DateTimeOffset.UnixEpoch;

        public int Level => 1;

        public uint CharacterGuid => guid;

        public string? CharacterName => Character;

        public bool AuditDone => true;

        public string LastDecision => "the book's writer";

        public OrderLeases? Leases => null;

        public OrderPolicy? Policy { get; } = new();

        public Dictionary<uint, (string Name, bool Worn)> HeldItems { get; } = [];

        public (string Name, bool Worn)? Held(uint item) => HeldItems.TryGetValue(item, out var held) ? held : null;

        public bool MoveOnWaiting => false;

        public string? UseTask(AutopilotTask task) => "the writer runs nothing";

        public string Start(bool person) => "the writer runs nothing";

        public string StopHere(string via) => "the writer runs nothing";

        public bool PauseByOrder(string via) => false;

        public void StopHome(string via)
        {
        }

        public string? AskSeat(AutopilotTask task, string why) => "seat-rate";
    }

    /// <summary>Writes a book for the character of <paramref name="guid"/> holding one pin of <paramref name="pinned"/> and one keep of <see cref="KeptWcid"/>, by the runner's own policy order.</summary>
    private static void WriteBook(MemoryCheckpointStore store, uint guid, uint pinned)
    {
        var dial = new WriterDial(guid);
        dial.HeldItems[pinned] = ("Pinned Ring", true);
        var runner = new CommandRunner(CommandRegistry.Default, dial, NullLogSink.Instance, new OrderBookBinding(store, Character, 1));
        runner.Tick(); // her guid and name are read: the book binds
        Assert.Equal("stored", runner.Policy("pin", $"0x{pinned:X8}", 1, "o1", person: false, dryRun: false).Name);
        Assert.Equal("stored", runner.Policy("keep", KeptWcid.ToString(System.Globalization.CultureInfo.InvariantCulture), KeptHave, "o2", person: false, dryRun: false).Name);
    }

    /// <summary>A process short of tapers at its start, so its start audit makes a trip first (<c>AutopilotAuditTests</c>), holding the kit and the piece the book pins; the piece's guid is the same in every process so made.</summary>
    private static (Process Process, uint Pinned) ShortOfTapers(ITestOutputHelper output)
    {
        var p = new Process(output, held: l => l.Name == "Prismatic Taper" ? l.TripUnder / 2 : l.Keep);
        p.World.OwnKit();
        return (p, p.World.Trip.Own("Pinned Ring", PinnedWcid, 0x8, 10));
    }

    /// <summary>What the trip's sale reads of the pins and keeps when the scenario asks for its first trip (the trip itself is the real one).</summary>
    private static Func<(bool Pinned, string? Kept)?> AtTheFirstTrip(Process p, uint pinned)
    {
        (bool, string?)? seen = null;
        p.World.Factory.Script = spec =>
        {
            if (spec.Kind == StationKinds.Logistics && seen is null)
            {
                seen = (Wardrobe.For(p.State).IsPinned(pinned), OrderKeeps.For(p.State).ReasonOf(KeptWcid));
            }

            return null;
        };
        return () => seen;
    }

    [Fact]
    public void Pins_and_keeps_survive_a_restart_through_the_book_and_are_read_before_the_start_audits_trip_and_a_re_created_characters_are_set_aside()
    {
        // the first process stored a pin and a keep for her; the second reads the book at its runner's construction
        var (second, pinned) = ShortOfTapers(output);
        var store = new MemoryCheckpointStore();
        WriteBook(store, VendorRig.Player, pinned);
        var runner = second.Open(store, 2);
        var pin = Assert.Single(second.Policy.Pins);
        var keep = Assert.Single(second.Policy.Keeps);
        Assert.Equal((pinned, "o1", KeptWcid, KeptHave, "o2"), (pin.Guid, pin.By.Single(), keep.Wcid, keep.Have, keep.By.Single()));
        Assert.NotNull(second.Policy.For(VendorRig.Player)); // the file's guid is hers

        var atTrip = AtTheFirstTrip(second, pinned);
        second.Logic.Toggle(second.View);
        Assert.True(second.RunUntil(() => second.Fighting), "the second run never fought");

        Assert.Equal((true, $"keep {KeptWcid} ({KeptHave}) by o2"), atTrip()); // the audit's trip is judged with the restored policy
        Assert.Equal(second.Policy.Revision, second.Logic.Scenario!.PolicyRead);
        var lines = second.World.Lines.ToList();
        var read = lines.FindIndex(l => l.StartsWith($"autopilot policy: read at the known state: 1 pin(s), 1 keep(s), revision {second.Policy.Revision}: pins 0x{pinned:X8}; keeps keep {KeptWcid} ({KeptHave}) by o2", StringComparison.Ordinal));
        var audit = lines.FindIndex(l => l.StartsWith("autopilot audit kit: short: Prismatic Taper ", StringComparison.Ordinal));
        Assert.True(read >= 0 && read < audit, $"the read (line {read}) before the audit's finding (line {audit})");
        Assert.DoesNotContain("set aside", runner.BookNote, StringComparison.Ordinal);

        // a re-created character: her name, another guid in the file. Her runner's first frame sets the book aside, its policy with it, and her run reads none
        var (recreated, same) = ShortOfTapers(output);
        Assert.Equal(pinned, same); // the same guid held: a pin of it would show
        var old = new MemoryCheckpointStore();
        WriteBook(old, VendorRig.Player + 1, pinned);
        var recreatedRunner = recreated.Open(old, 2);
        Assert.Single(recreated.Policy.Pins); // restored under the file's guid, which is not hers
        Assert.Null(recreated.Policy.For(VendorRig.Player));
        var recreatedAtTrip = AtTheFirstTrip(recreated, pinned);
        recreated.Logic.Toggle(recreated.View);
        Assert.True(recreated.RunUntil(() => recreated.Fighting), "the re-created character's run never fought");

        Assert.Equal((false, (string?)null), recreatedAtTrip());
        Assert.Empty(recreated.Policy.Pins);
        Assert.Empty(recreated.Policy.Keeps);
        Assert.Equal(VendorRig.Player, recreated.Policy.CharacterGuid); // bound to her: her own pins may be stored now
        Assert.Equal(recreated.Policy.Revision, recreated.Logic.Scenario!.PolicyRead);
        Assert.DoesNotContain(recreated.PolicyLines, l => l.StartsWith("autopilot policy: read at ", StringComparison.Ordinal) && !l.Contains(": 0 pin(s), 0 keep(s)", StringComparison.Ordinal));
        Assert.Contains("1 pin(s) and 1 keep(s) dropped", recreatedRunner.BookNote, StringComparison.Ordinal);
        Assert.NotNull(OrderBookData.Parse(Assert.Single(old.Aside), Character, out _)?.Policy); // the old book is kept aside, never deleted
    }

    /// <summary>Each stop of the table, as the runner and the dial are asked it.</summary>
    private static void Stop(Process p, string stop)
    {
        switch (stop)
        {
            case "person-stop":
                p.Runner.StopByPerson("chat");
                break;
            case "kill-switch":
                p.View.Actions.KillSwitch = true;
                p.Frame();
                p.View.Actions.KillSwitch = false;
                break;
            case "model-stop":
                p.Runner.StopAll("director", "steer-s1");
                break;
            case "exit":
                p.Runner.ExitBy(CommandRunner.OwnerBy, "steer-x1");
                break;
            case "clear":
                Assert.Equal(CommandEntryState.Answered, p.Runner.Submit("clear", "chat", person: true).State);
                break;
            default:
                throw new ArgumentException("no such stop: " + stop, nameof(stop));
        }
    }

    /// <param name="stop">The stop.</param>
    /// <param name="active">The name the waiting order ends with, or null when the stop leaves it on the book (a person's /clear takes off only what is queued).</param>
    /// <param name="queued">The name the queued order ends with.</param>
    [Theory]
    [InlineData("person-stop", "person-stopped", "person-stopped")]
    [InlineData("kill-switch", "kill-switch", "kill-switch")]
    [InlineData("model-stop", "stopped-by-director", "stopped-by-director")]
    [InlineData("exit", "exited-by-owner", "exited-by-owner")]
    [InlineData("clear", null, "cancelled")]
    public void A_stop_takes_its_orders_off_the_book_and_leaves_the_pins_and_keeps_and_the_next_run_reads_them(string stop, string? active, string queued)
    {
        var store = new MemoryCheckpointStore();
        var p = new Process(output);
        var pinned = p.World.Trip.Own("Pinned Ring", PinnedWcid, 0x8, 10);
        p.Open(store, 1);
        p.Frame(); // her guid and name are read: the book binds
        Assert.Equal("stored", p.Runner.Policy("pin", $"0x{pinned:X8}", 1, "o1", person: false, dryRun: false).Name);
        Assert.Equal("stored", p.Runner.Policy("keep", KeptWcid.ToString(System.Globalization.CultureInfo.InvariantCulture), KeptHave, "o2", person: false, dryRun: false).Name);
        var (revision, written) = (p.Policy.Revision, Stored(store).Policy!);
        p.Logic.Toggle(p.View);
        Assert.True(p.RunUntil(() => p.Fighting), "the run never fought");
        // a model's two orders for the stop to take off: the first asked of the run and waiting for its safe point, the second queued behind it
        var trip = p.Runner.Submit("trip", "desk", "t1", by: "director", kind: "trip");
        var rebuff = p.Runner.Submit("rebuff", "desk", "t2", by: "director", kind: "rebuff");
        Assert.Equal((CommandEntryState.Waiting, CommandEntryState.Queued), (trip.State, rebuff.State));

        Stop(p, stop);
        p.Runner.SaveNow();

        var book = Stored(store);
        var t2 = Assert.Single(book.History, h => h.Id == "t2");
        Assert.Equal((CommandEntryState.Cancelled, queued), (t2.State, t2.Name));
        if (active is null)
        {
            Assert.Equal(("t1", CommandEntryState.Waiting), (Assert.Single(book.Items).Id, book.Items[0].State)); // /clear leaves the one asked
        }
        else
        {
            Assert.Empty(book.Items);
            var t1 = Assert.Single(book.History, h => h.Id == "t1");
            Assert.Equal((CommandEntryState.Cancelled, active), (t1.State, t1.Name));
        }

        Assert.Equal(revision, p.Policy.Revision); // the policy is never an entry: no stop touched it
        Assert.Equal(Describe(written), Describe(book.Policy!));

        // the next process over the same book: restored, and read by her run at its first known state
        var next = new Process(output);
        Assert.Equal(pinned, next.World.Trip.Own("Pinned Ring", PinnedWcid, 0x8, 10));
        next.Open(store, 2);
        next.Logic.Toggle(next.View);
        Assert.True(next.RunUntil(() => next.Logic.Scenario is { PolicyRead: > 0 } s && s.PolicyRead == next.Policy.Revision), "the next run never read the policy");
        Assert.True(Wardrobe.For(next.State).IsPinned(pinned));
        Assert.Equal($"keep {KeptWcid} ({KeptHave}) by o2", OrderKeeps.For(next.State).ReasonOf(KeptWcid));
    }

    private static OrderBookData Stored(MemoryCheckpointStore store) =>
        OrderBookData.Parse(store.Json ?? throw new InvalidOperationException("no book was written"), Character, out var why) ?? throw new InvalidOperationException("the stored book does not read: " + why);

    private static string Describe(OrderPolicyData policy) =>
        string.Join(";", policy.Pins.Select(p => $"pin {p.Guid:X8} by {string.Join(",", p.By)} at {p.Utc:O}").Concat(policy.Keeps.Select(k => $"keep {k.Wcid} ({k.Have}) by {string.Join(",", k.By)} at {k.Utc:O}")));
}
