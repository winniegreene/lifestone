using System.Collections.Immutable;
using System.Globalization;
using System.Numerics;
using DatReaderWriter.Enums;
using Lifestone.Client.Session.Actions;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Magic;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;
using Kinds = Lifestone.Client.Session.Autopilot.Instructions.Kinds;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// M7 S5 items B2 to B6 (docs/instructions.md section 3, "Compiled errands"): the quest station runs an order's compiled errand from the journey's order quest book, over the quest's stand-in ACE (<see cref="QuestRig"/>). What these prove:
/// <list type="bullet">
/// <item>B2: the station finds a book key before the catalog (before: <see cref="KeyNotFoundException"/>, which ends an unattended run through the host's fault guard).</item>
/// <item>B3: a compiled quest reads no timer, is never stopped by one, is done when every step's check passed, records nothing, and names the step running (<see cref="QuestRun.CurrentStep"/>).</item>
/// <item>B4: a compiled wear, give or use acts on the copy pinned at the take (<see cref="QuestStep.ItemGuid"/>), or stops <c>&lt;kind&gt;:not-held</c>; a catalog step keeps the first held copy.</item>
/// <item>B5: a compiled wear takes off what is in its way and warns <c>took-off</c> for each piece, its cantrips named (the owner's ruling 5: a risk, never a refusal), but never more than the main pack has room for
/// (<c>wear:pack-full</c>, nothing sent); an unmet wield requirement stops <c>wear:cant-wield:&lt;token&gt;</c>.</item>
/// <item>B6: a compiled buy that dips into the order's reserve is paid and warned <c>purse-reserve</c>; a purse that cannot pay stops <c>buy:purse-short</c>, nothing sent.</item>
/// <item>The station's town trip read of a compiled go to a catalog vendor carries his guid, so a vendor behind a lever door stops by the door.</item>
/// </list>
/// The pieces, guids and NPCs are rig placeholders (no game fact is claimed of them); the vendor and the ware of the buy are the Atlan wand file's buy step, read from the catalog; the great cantrip is a row of the spell table's
/// extract (<see cref="AceCantripStatMods.FileName"/>), read there.
/// </summary>
public sealed class QuestStationCompiledTests
{
    /// <summary>ACE's <c>ItemType.Clothing</c> (vendor-eval/ACE/Source/ACE.Entity/Enum/ItemType.cs).</summary>
    private const uint ClothingType = 0x4;

    /// <summary>ACE's <c>EquipMask.HeadWear</c> (vendor-eval/ACE/Source/ACE.Entity/Enum/EquipMask.cs): the pieces' one valid location.</summary>
    private const uint HeadWear = 0x1;

    /// <summary>ACE's <c>CoverageMask.Head</c> (vendor-eval/ACE/Source/ACE.Entity/Enum/CoverageMask.cs): the pieces' coverage, so any two of them are in each other's way.</summary>
    private const uint Head = 0x4000;

    /// <summary>The rig's placeholder weenie classes of the pieces (no catalog item).</summary>
    private const uint HatWcid = 9_301, CapWcid = 9_302;

    private const uint HatA = 0x80000601, HatB = 0x80000602, Cap = 0x80000603;

    private const uint Npc = 0x7F682101;
    private const uint NpcWcid = 9_310;
    private const string NpcName = "Order Clerk";
    private const uint TokenWcid = 9_311;
    private const uint TokenA = 0x80000611, TokenB = 0x80000612;

    private static readonly Vector3 NpcAt = new(90, 12, 94);

    /// <summary>The first great attribute cantrip of the spell table's extract: what a useful great cantrip is to the keeper read (an attribute, so useful to every plan; <see cref="CantripJudge.Judge"/>).</summary>
    private static readonly CantripStatMod GreatAttribute = AceCantripStatMods.ById.Values.OrderBy(r => r.Id).First(r => KeepAsideRule.IsGreat(r.Name) && r.IsAttribute && !r.IsMultipleStat && CantripJudge.AttributeName(r.Key) is not null);

    private static QuestDone Sentinel => new(null, ErrandCompiler.DoneSentinel, null);

    private static QuestPlace Here => new(QuestRig.HomeCell, null, "home: the errand's own landblock");

    /// <summary>A compiled errand as the compiler marks one: the loader's record, then <c>with</c>.</summary>
    private static Quest Errand(string key, params QuestStep[] steps) => QuestRig.Quest(key, Sentinel, null, steps) with { Compiled = true };

    private static QuestStep Wear(int index, uint wcid, string name, uint? pinned) => QuestRig.Step(index, QuestStepKind.Wear, "wear " + name, item: new QuestThing(wcid, name)) with { ItemGuid = pinned };

    private static QuestStep GoHere(int index) => QuestRig.Step(index, QuestStepKind.Go, "to the place of the next step", place: Here);

    /// <summary>A rig whose spell table names the great cantrip, and a context over it (no timers store, no grounds) whose order book the tests fill.</summary>
    private sealed class World
    {
        private int _seen;
        private byte _wield = 60;
        private uint _identify = 900;

        public World()
        {
            Rig = new QuestRig();
            var spells = new Dictionary<uint, SpellInfo>(Rig.Caster.Table) { [GreatAttribute.Id] = WorldActionRig.Spell(GreatAttribute.Id, SpellType.Enchantment) with { Name = GreatAttribute.Name } };
            Context = new JourneyContext { Character = "Winnie", Account = "test-tools", Log = Rig.R.H.Log, Travel = Rig.Travel, Spells = spells, Grounds = [] };
        }

        public QuestRig Rig { get; }

        public JourneyContext Context { get; }

        public PlayerInventory Inventory => Rig.R.H.State.Self.Inventory;

        /// <summary>The wields sent, by guid, in order.</summary>
        public List<uint> Wields { get; } = [];

        /// <summary>The take-offs sent (the pack moves of a worn piece), by guid.</summary>
        public List<uint> TakeOffs { get; } = [];

        /// <summary>A piece in the main pack with its wear location and coverage.</summary>
        public void Piece(uint guid, uint wcid, string name)
        {
            var basis = ReducerHarness.Create(guid, ReducerHarness.Stamps(), null, name: name, itemType: ClothingType);
            var header = WeenieHeaderFlags.Container | WeenieHeaderFlags.ValidLocations | WeenieHeaderFlags.Priority;
            Rig.R.H.R.Reducer.OnCreateObject(Rig.R.H.R.Context, basis with { Weenie = basis.Weenie with { Header = header, WeenieClassId = wcid, ContainerId = WorldActionRig.Player, ValidLocations = HeadWear, Priority = Head } }, isUpdate: false);
            Rig.R.Server((p, seq) => AceM3Writers.PutObjInContainer(p, seq, guid, WorldActionRig.Player, 0, 0));
        }

        /// <summary>A piece she wears.</summary>
        public void Worn(uint guid, uint wcid, string name)
        {
            Piece(guid, wcid, name);
            Rig.R.Server((p, s) => AceM3Writers.WieldObject(p, s, guid, (int)HeadWear));
        }

        /// <summary>The piece's appraisal: its spell book is the great cantrip (the keeper read asks the appraisal, <see cref="CantripRoom.IsUsefulGreatPiece(GameState, uint, IReadOnlyDictionary{uint, SpellInfo}, CantripPlan, Action{string}, string)"/>).</summary>
        public void CastsTheGreatCantrip(uint guid) =>
            Rig.R.H.R.Reducer.OnIdentifyResponse(Rig.R.H.R.Context, new GameEventHeader(WorldActionRig.Player, ++_identify, 0x00C9), new IdentifyResponseMsg(
                guid, IdentifyResponseFlags.SpellBook, true, ImmutableDictionary<uint, int>.Empty, ImmutableDictionary<uint, long>.Empty, ImmutableDictionary<uint, bool>.Empty,
                ImmutableDictionary<uint, double>.Empty, ImmutableDictionary<uint, string>.Empty, ImmutableDictionary<uint, uint>.Empty, [GreatAttribute.Id], null, null, null, null, null, null, null, null));

        /// <summary>The piece's appraisal: one wield requirement of ACE's type <paramref name="type"/> (WieldRequirement, ACE.Entity/Enum @95ef426d) at <paramref name="difficulty"/>.</summary>
        public void Requires(uint guid, int type, int difficulty) =>
            Rig.R.H.R.Reducer.OnIdentifyResponse(Rig.R.H.R.Context, new GameEventHeader(WorldActionRig.Player, ++_identify, 0x00C9), new IdentifyResponseMsg(
                guid, IdentifyResponseFlags.IntStatsTable, true, ImmutableDictionary<uint, int>.Empty.Add(AppraisalIds.WieldType, type).Add(AppraisalIds.WieldDifficulty, difficulty), ImmutableDictionary<uint, long>.Empty,
                ImmutableDictionary<uint, bool>.Empty, ImmutableDictionary<uint, double>.Empty, ImmutableDictionary<uint, string>.Empty, ImmutableDictionary<uint, uint>.Empty, [], null, null, null, null, null, null, null, null));

        /// <summary>Her level as the wield read takes it (<see cref="QualitiesSkills.Level"/>).</summary>
        public int Level => new QualitiesSkills(Rig.R.H.State.Self.Qualities).Level;

        /// <summary>The player's own weenie with a main pack of <paramref name="capacity"/> slots (the read <see cref="Lifestone.Client.Session.Quartermaster.PackView.MainPackFree"/> takes first).</summary>
        public void PackCapacity(byte capacity)
        {
            var basis = ReducerHarness.Create(WorldActionRig.Player, ReducerHarness.Stamps(), null, name: "Winnie");
            Rig.R.H.R.Reducer.OnCreateObject(Rig.R.H.R.Context, basis with { Weenie = basis.Weenie with { Header = basis.Weenie.Header | WeenieHeaderFlags.ItemsCapacity, ItemsCapacity = capacity } }, isUpdate: false);
        }

        public bool IsWorn(uint guid) => Inventory.TryGetEquipped(guid, out var e) && e.Location != 0;

        /// <summary>The held copies of <paramref name="wcid"/> in the order a catalog step picks from (the step leg's own read, <see cref="GearInventory.Collect"/>): the first is the one a catalog step acts on.</summary>
        public List<uint> HeldInOrder(uint wcid)
        {
            var all = new List<uint>();
            GearInventory.Collect(Rig.R.H.State, all);
            all.RemoveAll(g => !Rig.R.H.State.Objects.TryGet(g, out var o) || o.Weenie.WeenieClassId != wcid);
            return all;
        }

        /// <summary>The copy of <paramref name="wcid"/> a catalog step does NOT pick (two are held): the one a pin must name for the test to tell the rules apart.</summary>
        public uint NotTheFirst(uint wcid)
        {
            var held = HeldInOrder(wcid);
            Assert.Equal(2, held.Count);
            return held[1];
        }

        public QuestRun Start(Quest quest)
        {
            Context.OrderQuests.Put(quest);
            return (QuestRun)new QuestStation(quest.Key).Start(Context);
        }

        public (QuestRun Run, ScenarioStatus Status) Run(QuestRun run, Action? also = null)
        {
            var (r, status) = Rig.Run(run, pump: () =>
            {
                Pump();
                also?.Invoke();
            });
            return ((QuestRun)r, status);
        }

        public string Dump => string.Join("\n", Rig.R.H.Log.Lines);

        /// <summary>ACE's side of a wield (the gear tests' answer: the container cleared, the wielded location, then the 0x0023) and the record of every take-off.</summary>
        private void Pump()
        {
            var sends = Rig.R.H.Net.Sends;
            for (; _seen < sends.Count; _seen++)
            {
                var s = sends[_seen];
                if (s.Kind == FakeSendKind.GetAndWieldItem)
                {
                    Wields.Add(s.Guid);
                    Rig.R.Raw(AceM3Writers.PublicUpdateInstanceId(++_wield, s.Guid, 3, 0));
                    Rig.R.Raw(AceM3Writers.PublicUpdatePropertyInt(_wield, s.Guid, 10, 0));
                    Rig.R.Server((p, q) => AceM3Writers.WieldObject(p, q, s.Guid, (int)s.Amount));
                }
                else if (s.Kind == FakeSendKind.PutItemInContainer && Inventory.Find(s.Guid).Kind == InventoryPlaceKind.Equipped)
                {
                    TakeOffs.Add(s.Guid); // the quest rig moves it into the pack (ACE's 0x0022)
                }
            }
        }
    }

    // ---------------------------------------------------------------------------------------------- B2: the book first

    [Fact]
    public void A_station_for_a_book_key_starts()
    {
        var w = new World();
        w.Piece(HatA, HatWcid, "Hat");
        var quest = Errand(ErrandCompiler.KeyPrefix + "g1.1", Wear(0, HatWcid, "Hat", HatA));
        w.Context.OrderQuests.Put(quest);

        var run = new QuestStation(quest.Key).Start(w.Context); // before B2: KeyNotFoundException ("no quest file 'order.g1.1'")

        var (ended, status) = w.Run((QuestRun)run);
        Assert.True(status == ScenarioStatus.Succeeded, ended.Failure + "\n" + w.Dump);
        Assert.Contains($"key={quest.Key} ", ended.VerdictFields(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_key_neither_in_the_book_nor_the_catalog_is_still_the_catalogs_miss()
    {
        var w = new World();

        var miss = Assert.Throws<KeyNotFoundException>(() => new QuestStation(ErrandCompiler.KeyPrefix + "g9.1").Start(w.Context)); // the scenario never starts such a key (G1: failed:errand:<key>:not-in-book)

        Assert.Contains(ErrandCompiler.KeyPrefix + "g9.1", miss.Message, StringComparison.Ordinal);
    }

    // ---------------------------------------------------------------------------------------------- B3: the whole-run frame

    [Fact]
    public void A_compiled_go_and_wear_ends_done_with_no_timer_and_the_same_key_runs_again()
    {
        var w = new World();
        w.Piece(HatA, HatWcid, "Hat");
        var quest = Errand(ErrandCompiler.KeyPrefix + "g2.1", GoHere(0), Wear(1, HatWcid, "Hat", HatA));

        var (first, status) = w.Run(w.Start(quest)); // before B3: done:not-seen (no reply, no item, no stamp)

        Assert.True(status == ScenarioStatus.Succeeded, first.Failure + "\n" + w.Dump);
        var fields = first.VerdictFields();
        Assert.Contains("steps=2/2 done=yes ", fields, StringComparison.Ordinal);
        Assert.Contains(" timer=none ok=yes fail=none", fields, StringComparison.Ordinal);
        Assert.True(first.QuestDone);
        Assert.True(w.IsWorn(HatA));
        Assert.Null(w.Context.QuestTimersInUse.Get(quest.Key)); // nothing recorded
        Assert.Single(w.Rig.Lines("done: compiled: every step's check passed"));
        Assert.DoesNotContain(w.Rig.R.H.Log.Lines, l => l.Contains("TODO(m6-quest-timers-no-store)", StringComparison.Ordinal));

        var (second, again) = w.Run((QuestRun)new QuestStation(quest.Key).Start(w.Context)); // the same key from the book again: no start:not-due
        Assert.True(again == ScenarioStatus.Succeeded, second.Failure + "\n" + w.Dump);
        Assert.Contains(" timer=none ok=yes fail=none", second.VerdictFields(), StringComparison.Ordinal);
        Assert.Single(w.Wields); // the second run found the hat worn: nothing sent again
    }

    [Fact]
    public void A_compiled_quest_reads_no_timer_and_is_never_stopped_by_one()
    {
        var w = new World();
        w.Piece(HatA, HatWcid, "Hat");
        var quest = Errand(ErrandCompiler.KeyPrefix + "g2.2", Wear(0, HatWcid, "Hat", HatA));
        w.Context.QuestTimersInUse.Complete(quest with { Compiled = false }, DateTimeOffset.UnixEpoch, QuestTimers.HowReply); // a record under the key that says "never due again" (a quest done once)
        Assert.False(w.Context.QuestTimersInUse.IsDue(quest, DateTimeOffset.UnixEpoch.AddDays(1)));

        var (run, status) = w.Run(w.Start(quest));

        Assert.True(status == ScenarioStatus.Succeeded, run.Failure + "\n" + w.Dump);
        Assert.DoesNotContain("start:not-due", run.VerdictFields(), StringComparison.Ordinal);
        Assert.Single(w.Rig.Lines($"quest start: {quest.Key}: a compiled order errand: no timer is read"));
        Assert.Empty(w.Rig.Lines($"quest key={quest.Key} character=")); // the timers' own line (QuestTimers.Line, state=done-once here) is not written for it
    }

    [Fact]
    public void A_failed_compiled_quest_records_nothing_and_names_its_step()
    {
        var w = new World();
        var quest = Errand(ErrandCompiler.KeyPrefix + "g2.3", GoHere(0), Wear(1, HatWcid, "Hat", HatA)); // the hat was never held

        var (run, status) = w.Run(w.Start(quest));

        Assert.Equal(ScenarioStatus.Failed, status);
        var fields = run.VerdictFields();
        Assert.Contains("steps=1/2 done=no ", fields, StringComparison.Ordinal);
        Assert.Contains(" timer=none ok=no fail=wear:not-held", fields, StringComparison.Ordinal);
        Assert.Empty(w.Context.QuestTimersInUse.Entries);
        Assert.Null(run.CurrentStep);
    }

    [Fact]
    public void The_current_step_names_the_running_step_and_is_null_after()
    {
        var w = new World();
        w.Piece(HatA, HatWcid, "Hat");
        var quest = Errand(ErrandCompiler.KeyPrefix + "g2.4", GoHere(0), Wear(1, HatWcid, "Hat", HatA));
        var run = w.Start(quest);
        Assert.Null(run.CurrentStep);
        var atTheWield = new List<int?>();

        w.Run(run, () =>
        {
            if (w.Wields.Count > atTheWield.Count)
            {
                atTheWield.Add(run.CurrentStep);
            }
        });

        Assert.Equal([1], atTheWield); // the wear is step 1
        Assert.Null(run.CurrentStep);
    }

    // ---------------------------------------------------------------------------------------------- B4: the pinned copy

    [Fact]
    public void A_compiled_wear_puts_on_the_pinned_copy_not_the_first()
    {
        var w = new World();
        w.Piece(HatA, HatWcid, "Hat");
        w.Piece(HatB, HatWcid, "Hat");
        var first = w.HeldInOrder(HatWcid)[0];
        var pinned = w.NotTheFirst(HatWcid);

        var (run, status) = w.Run(w.Start(Errand(ErrandCompiler.KeyPrefix + "g3.1", Wear(0, HatWcid, "Hat", pinned))));

        Assert.True(status == ScenarioStatus.Succeeded, run.Failure + "\n" + w.Dump);
        Assert.Equal([pinned], w.Wields); // before B4: the first held copy
        Assert.True(w.IsWorn(pinned));
        Assert.False(w.IsWorn(first));
    }

    [Fact]
    public void A_compiled_wear_whose_pinned_copy_is_gone_stops_not_held_and_sends_nothing()
    {
        var w = new World();
        w.Piece(HatA, HatWcid, "Hat"); // another copy of the class is held, but not the one pinned

        var (run, status) = w.Run(w.Start(Errand(ErrandCompiler.KeyPrefix + "g3.2", Wear(0, HatWcid, "Hat", HatB))));

        Assert.Equal(ScenarioStatus.Failed, status);
        Assert.Contains("fail=wear:not-held", run.VerdictFields(), StringComparison.Ordinal);
        Assert.Contains($"0x{HatB:X8}", run.Failure, StringComparison.Ordinal);
        Assert.Empty(w.Wields);
    }

    [Fact]
    public void A_catalog_wear_ignores_a_pin_and_keeps_the_first_held_copy()
    {
        var w = new World();
        w.Piece(HatA, HatWcid, "Hat");
        w.Piece(HatB, HatWcid, "Hat");
        var first = w.HeldInOrder(HatWcid)[0];
        var quest = QuestRig.Quest("test-wear-first", new QuestDone(null, "x", null), null, Wear(0, HatWcid, "Hat", w.NotTheFirst(HatWcid))); // not compiled: the pin is not read

        w.Run(new QuestRun(w.Context, quest, JourneyPlans.FromHome, null, "0-0"));

        Assert.Equal([first], w.Wields);
    }

    [Fact]
    public void A_compiled_give_hands_over_the_pinned_copy_or_stops_not_held()
    {
        var w = new World();
        w.Rig.Npc(Npc, NpcName, NpcWcid, QuestRig.HomeCell, NpcAt);
        w.Rig.PackItem(TokenA, TokenWcid, "Token");
        w.Rig.PackItem(TokenB, TokenWcid, "Token");
        w.Rig.OnGive[Npc] = item => w.Rig.Taken(item, Npc, NpcName, "Token");
        QuestStep Give(uint pinned) => QuestRig.Step(0, QuestStepKind.Give, "the token", target: new QuestThing(NpcWcid, NpcName), item: new QuestThing(TokenWcid, "Token")) with { ItemGuid = pinned };
        var first = w.HeldInOrder(TokenWcid)[0];
        var pinned = w.NotTheFirst(TokenWcid);

        var (run, status) = w.Run(w.Start(Errand(ErrandCompiler.KeyPrefix + "g3.3", Give(pinned))));

        Assert.True(status == ScenarioStatus.Succeeded, run.Failure + "\n" + w.Dump);
        Assert.Equal([$"give:{pinned:X8}@{Npc:X8}"], w.Rig.Events.Where(e => e.StartsWith("give:", StringComparison.Ordinal))); // before B4: the first held copy
        Assert.True(w.Inventory.Contains(first));

        var (gone, ended) = w.Run(w.Start(Errand(ErrandCompiler.KeyPrefix + "g3.4", Give(pinned)))); // the pinned copy was given: only the other is held
        Assert.Equal(ScenarioStatus.Failed, ended);
        Assert.Contains("fail=give:not-held", gone.VerdictFields(), StringComparison.Ordinal);
        Assert.Single(w.Rig.Events, e => e.StartsWith("give:", StringComparison.Ordinal)); // nothing more was given
    }

    [Fact]
    public void A_compiled_use_with_an_item_uses_the_pinned_copy_or_stops_not_held()
    {
        var w = new World();
        w.Rig.Npc(Npc, NpcName, NpcWcid, QuestRig.HomeCell, NpcAt);
        w.Rig.PackItem(TokenA, TokenWcid, "Token");
        w.Rig.PackItem(TokenB, TokenWcid, "Token");
        w.Rig.OnRecipe = (_, _) => w.Rig.Tell(Npc, NpcName, "Received.");
        QuestStep Use(uint pinned) => QuestRig.Step(0, QuestStepKind.Use, "the token on the clerk", target: new QuestThing(NpcWcid, NpcName), item: new QuestThing(TokenWcid, "Token"), expect: new QuestExpect("Received.", null, null)) with { ItemGuid = pinned };

        var pinned = w.NotTheFirst(TokenWcid);

        var (run, status) = w.Run(w.Start(Errand(ErrandCompiler.KeyPrefix + "g3.5", Use(pinned))));

        Assert.True(status == ScenarioStatus.Succeeded, run.Failure + "\n" + w.Dump);
        Assert.Equal([$"recipe:{pinned:X8}@{Npc:X8}"], w.Rig.Events.Where(e => e.StartsWith("recipe:", StringComparison.Ordinal))); // before B4: the first held copy

        var (gone, ended) = w.Run(w.Start(Errand(ErrandCompiler.KeyPrefix + "g3.6", Use(0x80000619))));
        Assert.Equal(ScenarioStatus.Failed, ended);
        Assert.Contains("fail=use:not-held", gone.VerdictFields(), StringComparison.Ordinal);
        Assert.Single(w.Rig.Events, e => e.StartsWith("recipe:", StringComparison.Ordinal));
    }

    // ---------------------------------------------------------------------------------------------- B5: the great-cantrip guard

    [Fact]
    public void A_compiled_wear_takes_off_a_worn_useful_great_cantrip_piece_and_names_it_with_its_cantrips()
    {
        var w = new World();
        w.Worn(HatA, HatWcid, "Keeper Hat");
        w.CastsTheGreatCantrip(HatA);
        w.Piece(Cap, CapWcid, "Plain Cap");
        Assert.True(CantripRoom.IsUsefulGreatPiece(w.Rig.R.H.State, HatA, w.Context.Spells)); // the world's own keeper read: a keeper
        var sendsBefore = w.Rig.R.H.Net.Sends.Count;

        var (run, status) = w.Run(w.Start(Errand(ErrandCompiler.KeyPrefix + "g4.1", Wear(0, CapWcid, "Plain Cap", Cap)))); // the owner's ruling 5: an order may order it

        Assert.True(status == ScenarioStatus.Succeeded, run.Failure + "\n" + w.Dump);
        Assert.Equal([HatA], w.TakeOffs);
        Assert.Equal([Cap], w.Wields);
        Assert.Equal([FakeSendKind.PutItemInContainer, FakeSendKind.GetAndWieldItem], StationSends(w, sendsBefore)); // the take-off, then the wield: nothing else
        Assert.True(w.IsWorn(Cap));
        var hat = HatA.ToString("X8", CultureInfo.InvariantCulture);
        var warning = Assert.Single(run.Warnings);
        Assert.Equal(0, warning.Step);
        Assert.StartsWith($"{CompiledWearGuard.TookOff}: 'Keeper Hat' 0x{hat}", warning.Warning, StringComparison.Ordinal);
        Assert.Contains("cantrips: " + GreatAttribute.Name, warning.Warning, StringComparison.Ordinal); // each cantrip by name
        Assert.Contains($"the worn 'Keeper Hat' 0x{hat} casts a great cantrip useful to her", warning.Warning, StringComparison.Ordinal); // the guard's own words (GreatOnBody.KeepsOn), read but not obeyed
        Assert.Equal(run.Warnings, QuestRun.WarningsOf(run.VerdictFields())); // the verdict carries them to the scenario
        Assert.Single(w.Rig.R.H.Log.Lines, l => l.Contains($"order warning: step 0 (0:wear) of {ErrandCompiler.KeyPrefix}g4.1: {CompiledWearGuard.TookOff}: 'Keeper Hat' 0x{hat}", StringComparison.Ordinal)); // the Warn line names the quest key and the step
    }

    [Fact]
    public void A_compiled_wear_names_a_take_off_with_no_appraisal_and_takes_it_off()
    {
        var w = new World();
        w.Worn(HatA, HatWcid, "Old Hat"); // never appraised
        w.Piece(Cap, CapWcid, "New Cap");

        var (run, status) = w.Run(w.Start(Errand(ErrandCompiler.KeyPrefix + "g4.4", Wear(0, CapWcid, "New Cap", Cap))));

        Assert.True(status == ScenarioStatus.Succeeded, run.Failure + "\n" + w.Dump);
        Assert.Equal([HatA], w.TakeOffs);
        var warning = Assert.Single(run.Warnings).Warning;
        Assert.StartsWith($"{CompiledWearGuard.TookOff}: 'Old Hat' 0x{HatA:X8}", warning, StringComparison.Ordinal);
        Assert.Contains(CompiledWearGuard.UnappraisedTodo, warning, StringComparison.Ordinal);
    }

    [Fact]
    public void A_compiled_wear_of_a_weenie_with_no_pin_and_no_copy_held_stops_not_held_and_sends_nothing()
    {
        var w = new World(); // the take left the wear to its step (an earlier buy was to bring the cap), and nothing brought one
        var sendsBefore = w.Rig.R.H.Net.Sends.Count;

        var (run, status) = w.Run(w.Start(Errand(ErrandCompiler.KeyPrefix + "g4.5", Wear(0, CapWcid, "Plain Cap", null))));

        Assert.Equal(ScenarioStatus.Failed, status);
        Assert.Contains("fail=wear:not-held", run.VerdictFields(), StringComparison.Ordinal);
        Assert.Empty(StationSends(w, sendsBefore));
    }

    [Fact]
    public void A_compiled_wear_with_no_pin_wears_the_first_held_unworn_copy_and_reads_the_one_guard_there()
    {
        var w = new World();
        w.Worn(HatA, HatWcid, "Keeper Hat");
        w.CastsTheGreatCantrip(HatA);
        w.Piece(Cap, CapWcid, "Plain Cap"); // what the earlier buy brought

        var (run, status) = w.Run(w.Start(Errand(ErrandCompiler.KeyPrefix + "g4.6", Wear(0, CapWcid, "Plain Cap", null))));

        Assert.True(status == ScenarioStatus.Succeeded, run.Failure + "\n" + w.Dump);
        Assert.Equal([Cap], w.Wields);
        Assert.Equal([HatA], w.TakeOffs);
        Assert.Equal(2, run.Warnings.Count);
        Assert.StartsWith($"cant-wield:unappraised: 'Plain Cap' 0x{Cap:X8}", run.Warnings[0].Warning, StringComparison.Ordinal); // the brought copy's requirements, first read at the step
        Assert.StartsWith($"{CompiledWearGuard.TookOff}: 'Keeper Hat' 0x{HatA:X8}", run.Warnings[1].Warning, StringComparison.Ordinal);
    }

    [Fact]
    public void The_warnings_field_carries_each_steps_words_through_spaces_commas_and_colons()
    {
        string[] words = ["took-off: 'A, B' 0x80000601 (cantrips: Major Strength; x=y)", "purse-reserve: the coin 1500, the cost 1000"];
        var fields = "key=k steps=2/2 done=yes " + QuestRun.WarningsFieldOf([(0, words[0]), (3, words[1])]) + " why=x";

        Assert.Equal([(0, words[0]), (3, words[1])], QuestRun.WarningsOf(fields));
        Assert.Empty(QuestRun.WarningsOf("key=k steps=1/1 done=yes ok=yes fail=none"));
        Assert.Equal(string.Empty, QuestRun.WarningsFieldOf([]));
    }

    /// <summary>
    /// The sends after <paramref name="before"/> that the station made, by kind. The Action API's own HouseQuery (<c>ActionApi.Update</c>'s <c>QueryHouseAtSetup</c>: once per world entry, at the player's setup, so on the run's
    /// first tick) is the session's, not the station's, and is left out.
    /// </summary>
    private static FakeSendKind[] StationSends(World w, int before) => [.. w.Rig.R.H.Net.Sends.Skip(before).Where(s => s.Kind != FakeSendKind.HouseQuery).Select(s => s.Kind)];

    [Fact]
    public void A_compiled_wear_takes_off_a_plain_piece_in_its_way_and_wears()
    {
        var w = new World();
        w.Worn(HatA, HatWcid, "Old Hat"); // no great cantrip: the guard holds nothing
        w.Piece(Cap, CapWcid, "New Cap");

        var (run, status) = w.Run(w.Start(Errand(ErrandCompiler.KeyPrefix + "g4.2", Wear(0, CapWcid, "New Cap", Cap))));

        Assert.True(status == ScenarioStatus.Succeeded, run.Failure + "\n" + w.Dump);
        Assert.Equal([HatA], w.TakeOffs);
        Assert.Equal([Cap], w.Wields);
        Assert.True(w.IsWorn(Cap));
        Assert.StartsWith($"{CompiledWearGuard.TookOff}: 'Old Hat' 0x{HatA:X8}", Assert.Single(run.Warnings).Warning, StringComparison.Ordinal); // every piece taken off is named
    }

    [Fact]
    public void A_compiled_wear_with_no_room_for_its_take_offs_stops_pack_full()
    {
        var w = new World();
        w.Worn(HatA, HatWcid, "Old Hat");
        w.Piece(Cap, CapWcid, "New Cap");
        w.PackCapacity(1); // the cap fills the main pack: no slot for the hat coming off
        Assert.Equal(0, Lifestone.Client.Session.Quartermaster.PackView.MainPackFree(w.Rig.R.H.State));
        var sendsBefore = w.Rig.R.H.Net.Sends.Count;

        var (run, status) = w.Run(w.Start(Errand(ErrandCompiler.KeyPrefix + "g4.3", Wear(0, CapWcid, "New Cap", Cap))));

        Assert.Equal(ScenarioStatus.Failed, status);
        Assert.Contains("fail=wear:pack-full", run.VerdictFields(), StringComparison.Ordinal);
        Assert.Empty(w.TakeOffs);
        Assert.Empty(w.Wields);
        Assert.Empty(StationSends(w, sendsBefore)); // a fact still refuses, and nothing is sent
        Assert.Empty(run.Warnings);
    }

    [Fact]
    public void The_wear_guard_is_one_pure_read_an_orders_check_before_can_ask()
    {
        var w = new World();
        w.Worn(HatA, HatWcid, "Keeper Hat");
        w.CastsTheGreatCantrip(HatA);
        w.Piece(Cap, CapWcid, "Plain Cap");
        var state = w.Rig.R.H.State;

        var keeper = CompiledWearGuard.Judge(state, w.Context.Dungeon, w.Context.Spells, Cap);
        Assert.Null(keeper.Refusal); // the owner's ruling 5: the great cantrip is a risk an order is warned of, never a refusal
        Assert.Equal([HatA], keeper.TakeOff.Select(d => d.Guid));
        Assert.Equal([HatA], keeper.Kept.Select(k => k.Guid)); // the rule itself is read as before
        Assert.Empty(keeper.Unappraised);
        var note = Assert.Single(keeper.Notes);
        Assert.Equal((HatA, "Keeper Hat", true), (note.Guid, note.Name, note.Appraised));
        Assert.Equal([GreatAttribute.Name], note.Cantrips);
        var kept = Assert.Single(keeper.KeptWarnings());
        Assert.StartsWith($"{CompiledWearGuard.KeepsGreatCantrip}:0x{HatA:X8}: ", kept, StringComparison.Ordinal);
        Assert.Contains("cantrips: " + GreatAttribute.Name, kept, StringComparison.Ordinal);

        var reverse = CompiledWearGuard.Judge(state, w.Context.Dungeon, w.Context.Spells, HatA); // the keeper itself is worn: nothing in its way
        Assert.Null(reverse.Refusal);
        Assert.Empty(reverse.TakeOff);

        var plain = new World();
        plain.Worn(HatA, HatWcid, "Old Hat");
        plain.Piece(Cap, CapWcid, "New Cap");
        var free = CompiledWearGuard.Judge(plain.Rig.R.H.State, plain.Context.Dungeon, plain.Context.Spells, Cap);
        Assert.Null(free.Refusal);
        Assert.Equal([HatA], free.TakeOff.Select(d => d.Guid));
        Assert.Equal([HatA], free.Unappraised); // read loudly by the caller: TODO(m7-equip-takeoff-unappraised)
        Assert.Contains("the take-offs: 'Old Hat' 0x", free.Why, StringComparison.Ordinal);
        Assert.Empty(free.KeptWarnings());
        Assert.False(Assert.Single(free.Notes).Appraised);

        plain.PackCapacity(1);
        Assert.Equal(CompiledWearGuard.PackFull, CompiledWearGuard.Judge(plain.Rig.R.H.State, plain.Context.Dungeon, plain.Context.Spells, Cap).Refusal);

        var unknown = CompiledWearGuard.Judge(state, w.Context.Dungeon, w.Context.Spells, 0x80000699); // no such object: the wear names it
        Assert.Null(unknown.Refusal);
        Assert.Empty(unknown.TakeOff);
    }

    // ---------------------------------------------------------------------------------------------- pins (docs/instructions.md section 4, "Pins and keeps")

    [Fact]
    public void The_guard_refuses_a_models_wear_that_takes_off_a_pinned_piece_and_lets_a_persons_wear_take_it_off()
    {
        var w = new World();
        w.Worn(HatA, HatWcid, "Old Hat");
        w.Piece(Cap, CapWcid, "New Cap");
        var state = w.Rig.R.H.State;
        Lifestone.Client.Session.Quartermaster.Wardrobe.For(state).StatePins(new HashSet<uint> { HatA }, 1);

        var model = CompiledWearGuard.Judge(state, w.Context.Dungeon, w.Context.Spells, Cap);
        Assert.Equal(CompiledWearGuard.SlotPinned, model.Refusal); // a fact: the owner's standing order, never a risk run past
        Assert.Empty(model.TakeOff);
        Assert.Contains($"0x{HatA:X8} 'Old Hat' is pinned", model.Why, StringComparison.Ordinal);
        Assert.Contains($"send policy unpin 0x{HatA:X8} (the owner) or /unpin 0x{HatA:X8}", model.Why, StringComparison.Ordinal);

        var person = CompiledWearGuard.Judge(state, w.Context.Dungeon, w.Context.Spells, Cap, personWear: true);
        Assert.Null(person.Refusal); // a person's own wear always wins
        Assert.Equal([HatA], person.TakeOff.Select(d => d.Guid));

        Lifestone.Client.Session.Quartermaster.Wardrobe.For(state).StatePins(new HashSet<uint>(), 2);
        var unpinned = CompiledWearGuard.Judge(state, w.Context.Dungeon, w.Context.Spells, Cap);
        Assert.Null(unpinned.Refusal); // no pin: today's answer
        Assert.Equal([HatA], unpinned.TakeOff.Select(d => d.Guid));
    }

    [Fact]
    public void A_models_compiled_wear_over_a_pinned_piece_stops_slot_pinned_and_sends_nothing()
    {
        var w = new World();
        w.Worn(HatA, HatWcid, "Old Hat");
        w.Piece(Cap, CapWcid, "New Cap");
        Lifestone.Client.Session.Quartermaster.Wardrobe.For(w.Rig.R.H.State).StatePins(new HashSet<uint> { HatA }, 1);
        var sendsBefore = w.Rig.R.H.Net.Sends.Count;

        var (run, status) = w.Run(w.Start(Errand(ErrandCompiler.KeyPrefix + "g4.7", Wear(0, CapWcid, "New Cap", Cap))));

        Assert.Equal(ScenarioStatus.Failed, status);
        Assert.Contains("fail=wear:slot-pinned", run.VerdictFields(), StringComparison.Ordinal);
        Assert.Empty(w.TakeOffs);
        Assert.Empty(w.Wields);
        Assert.Empty(StationSends(w, sendsBefore));
        Assert.True(w.IsWorn(HatA));
    }

    [Fact]
    public void A_persons_compiled_wear_takes_the_pinned_piece_off_warned_and_wears()
    {
        var w = new World();
        w.Worn(HatA, HatWcid, "Old Hat");
        w.Piece(Cap, CapWcid, "New Cap");
        var wardrobe = Lifestone.Client.Session.Quartermaster.Wardrobe.For(w.Rig.R.H.State);
        wardrobe.StatePins(new HashSet<uint> { HatA }, 1);

        var (run, status) = w.Run(w.Start(Errand(ErrandCompiler.KeyPrefix + "g4.8", Wear(0, CapWcid, "New Cap", Cap) with { PersonWear = true })));

        Assert.True(status == ScenarioStatus.Succeeded, run.Failure + "\n" + w.Dump);
        Assert.Equal([HatA], w.TakeOffs);
        Assert.Equal([Cap], w.Wields);
        Assert.Contains(run.Warnings, x => x.Warning.StartsWith($"{CompiledWearGuard.SlotPinned}:0x{HatA:X8}: 'Old Hat' is pinned; a person's wear wins: it comes off and stays pinned, not worn", StringComparison.Ordinal));
        Assert.True(wardrobe.IsPinned(HatA)); // the pin stays on the piece, now not worn
    }

    [Fact]
    public void A_catalog_wear_over_a_pinned_piece_takes_the_blocker_road_and_leaves_its_piece_in_the_pack()
    {
        var w = new World();
        w.Worn(HatA, HatWcid, "Old Hat");
        w.Piece(Cap, CapWcid, "Plain Cap");
        Lifestone.Client.Session.Quartermaster.Wardrobe.For(w.Rig.R.H.State).StatePins(new HashSet<uint> { HatA }, 1);
        var quest = QuestRig.Quest("test-wear-pinned", new QuestDone(null, "x", null), null, Wear(0, CapWcid, "Plain Cap", null));

        w.Run(new QuestRun(w.Context, quest, JourneyPlans.FromHome, null, "0-0"));

        Assert.Empty(w.TakeOffs);
        Assert.Empty(w.Wields);
        Assert.True(w.IsWorn(HatA));
        Assert.Contains($"Plain Cap ({CapWcid}) is left in the pack: Old Hat (0x{HatA:X8}) is pinned (policy): never taken off", w.Dump, StringComparison.Ordinal);
    }

    [Fact]
    public void A_catalog_wear_keeps_its_old_take_off_rule_the_guard_is_the_compiled_errands()
    {
        var w = new World();
        w.Worn(HatA, HatWcid, "Keeper Hat");
        w.CastsTheGreatCantrip(HatA);
        w.Piece(Cap, CapWcid, "Plain Cap");
        var quest = QuestRig.Quest("test-wear-guard", new QuestDone(null, "x", null), null, Wear(0, CapWcid, "Plain Cap", null)); // a file quest's wear, as the Academy's and the Atlan wand's

        w.Run(new QuestRun(w.Context, quest, JourneyPlans.FromHome, null, "0-0"));

        Assert.Equal([HatA], w.TakeOffs); // unchanged by S5 (the file quests' pieces are the quest's own)
    }

    // ---------------------------------------------------------------------------------------------- the person's controls over an order's acts

    [Fact]
    public void A_compiled_wear_under_dry_run_sends_no_take_off_and_no_wield()
    {
        var w = new World();
        w.Worn(HatA, HatWcid, "Old Hat");
        w.Piece(Cap, CapWcid, "New Cap");
        w.Rig.R.Api.DryRun = true;
        var sendsBefore = w.Rig.R.H.Net.Sends.Count;

        var (run, status) = w.Run(w.Start(Errand(ErrandCompiler.KeyPrefix + "g6.1", Wear(0, CapWcid, "New Cap", Cap))));

        Assert.Equal(ScenarioStatus.Failed, status); // nothing was worn: the step's own check after names it
        Assert.Contains("fail=wear:not-worn", run.VerdictFields(), StringComparison.Ordinal);
        Assert.Empty(w.TakeOffs);
        Assert.Empty(w.Wields);
        Assert.DoesNotContain(StationSends(w, sendsBefore), k => k is FakeSendKind.PutItemInContainer or FakeSendKind.GetAndWieldItem);
        Assert.Contains(w.Rig.R.H.Log.Lines, l => l.Contains("dry run: ", StringComparison.Ordinal)); // the automation's acts, dry-run as every other one
        Assert.True(w.IsWorn(HatA));
    }

    [Fact]
    public void The_kill_switch_stops_a_compiled_wears_wield_after_its_take_off()
    {
        var w = new World();
        w.Worn(HatA, HatWcid, "Old Hat");
        w.Piece(Cap, CapWcid, "New Cap");

        var (run, status) = w.Run(w.Start(Errand(ErrandCompiler.KeyPrefix + "g6.2", Wear(0, CapWcid, "New Cap", Cap))), () =>
        {
            if (w.TakeOffs.Count > 0 && !w.Rig.R.Api.KillSwitch)
            {
                w.Rig.R.Api.KillSwitch = true; // a person turns it on while the order's wear runs: the take-off is out, the wield is not
            }
        });

        Assert.Equal([HatA], w.TakeOffs); // an act already sent cannot be called back
        Assert.Empty(w.Wields);
        Assert.Equal(ScenarioStatus.Failed, status);
        Assert.Contains("fail=wear:not-worn", run.VerdictFields(), StringComparison.Ordinal);
        Assert.Contains(w.Rig.R.H.Log.Lines, l => l.Contains("wear: Wield New Cap", StringComparison.Ordinal) && l.Contains(ActionApi.KillSwitchRefusal, StringComparison.Ordinal));
    }

    [Fact]
    public void The_kill_switch_stops_a_compiled_give_and_a_compiled_use()
    {
        var w = new World();
        w.Rig.Npc(Npc, NpcName, NpcWcid, QuestRig.HomeCell, NpcAt);
        w.Rig.PackItem(TokenA, TokenWcid, "Token");
        w.Rig.OnGive[Npc] = item => w.Rig.Taken(item, Npc, NpcName, "Token");
        w.Rig.OnRecipe = (_, _) => w.Rig.Tell(Npc, NpcName, "Received.");
        w.Rig.R.Api.KillSwitch = true;
        var give = QuestRig.Step(0, QuestStepKind.Give, "the token", target: new QuestThing(NpcWcid, NpcName), item: new QuestThing(TokenWcid, "Token")) with { ItemGuid = TokenA };
        var use = QuestRig.Step(0, QuestStepKind.Use, "the token on the clerk", target: new QuestThing(NpcWcid, NpcName), item: new QuestThing(TokenWcid, "Token"), expect: new QuestExpect("Received.", null, null)) with { ItemGuid = TokenA };

        var (gave, given) = w.Run(w.Start(Errand(ErrandCompiler.KeyPrefix + "g6.3", give)));
        var (used, usedStatus) = w.Run(w.Start(Errand(ErrandCompiler.KeyPrefix + "g6.4", use)));

        Assert.Equal((ScenarioStatus.Failed, ScenarioStatus.Failed), (given, usedStatus));
        Assert.DoesNotContain(w.Rig.Events, e => e.StartsWith("give:", StringComparison.Ordinal) || e.StartsWith("recipe:", StringComparison.Ordinal)); // neither reached the server
        Assert.True(w.Inventory.Contains(TokenA));
        Assert.Contains(w.Rig.R.H.Log.Lines, l => l.Contains("give: Token", StringComparison.Ordinal) && l.Contains(ActionApi.KillSwitchRefusal, StringComparison.Ordinal));
        Assert.Contains(w.Rig.R.H.Log.Lines, l => l.Contains("use: Order Clerk", StringComparison.Ordinal) && l.Contains(ActionApi.KillSwitchRefusal, StringComparison.Ordinal));
        Assert.NotNull(gave.Failure);
        Assert.NotNull(used.Failure);
    }

    // ---------------------------------------------------------------------------------------------- the wield requirement at an unpinned wear

    [Fact]
    public void A_compiled_wear_of_a_copy_whose_level_requirement_is_unmet_stops_cant_wield_and_takes_nothing_off()
    {
        var w = new World(); // the take left the wear to its step: an earlier buy brought the cap
        w.Worn(HatA, HatWcid, "Old Hat");
        w.Piece(Cap, CapWcid, "New Cap");
        w.Requires(Cap, 7, w.Level + 1); // ACE's WieldRequirement.Level (7): one level over hers
        var sendsBefore = w.Rig.R.H.Net.Sends.Count;

        var (run, status) = w.Run(w.Start(Errand(ErrandCompiler.KeyPrefix + "g7.1", Wear(0, CapWcid, "New Cap", null))));

        Assert.Equal(ScenarioStatus.Failed, status);
        Assert.Contains("fail=wear:cant-wield:level", run.VerdictFields(), StringComparison.Ordinal);
        Assert.Empty(w.TakeOffs);
        Assert.Empty(w.Wields);
        Assert.Empty(StationSends(w, sendsBefore)); // a fact refuses before anything is sent
        Assert.True(w.IsWorn(HatA));
    }

    [Fact]
    public void A_compiled_wear_of_an_unappraised_copy_with_no_pin_names_its_unread_requirements_and_wears()
    {
        var w = new World();
        w.Piece(Cap, CapWcid, "New Cap"); // never appraised: what a fresh buy brings

        var (run, status) = w.Run(w.Start(Errand(ErrandCompiler.KeyPrefix + "g7.2", Wear(0, CapWcid, "New Cap", null))));

        Assert.True(status == ScenarioStatus.Succeeded, run.Failure + "\n" + w.Dump); // the owner's ruling 5: a requirement not read is a risk, and the server's answer to the wield decides
        Assert.Equal([Cap], w.Wields);
        var warning = Assert.Single(run.Warnings);
        Assert.Equal(0, warning.Step);
        Assert.StartsWith("cant-wield:unappraised: 'New Cap' 0x", warning.Warning, StringComparison.Ordinal);
    }

    // ---------------------------------------------------------------------------------------------- B6: the order's reserve

    /// <summary>The scripted shop of the catalog's one buy step (the Atlan wand file's: its vendor and its ware), the coin <see cref="ShopCoins"/>, the row at <see cref="ShopPrice"/>.</summary>
    private sealed class Counter
    {
        /// <summary>The rig's guid for the vendor.</summary>
        public const uint Vendor = 0x790D0103;

        public Counter()
        {
            File = QuestCatalog.Get("atlan-wand").Steps.First(s => s.Kind == QuestStepKind.Buy);
            W = new World();
            Rig = new VendorRig(W.Rig.R, ShopCoins);
            Shops = new ScriptedShop(Rig);
            Rig.PlaceAt(Vendor, File.Target!.Name, QuestRig.HomeCell, NpcAt, 3f, File.Target.Wcid!.Value);
            Shops.Add(Vendor, VendorRig.MiscType).Rows.Add((-1, 0x80006101, File.Item!.Name, File.Item.Wcid!.Value, VendorRig.MiscType, ShopPrice));
            W.Rig.OnOpen[Vendor] = () => { }; // the shop's side answers the Use of the vendor
        }

        /// <summary>The coin she holds (a rig value).</summary>
        public const int ShopCoins = 1_500;

        /// <summary>The scripted shop's price of one (the wire's, a rig value; no game fact).</summary>
        public const int ShopPrice = 1_000;

        public QuestStep File { get; }

        public World W { get; }

        public VendorRig Rig { get; }

        public ScriptedShop Shops { get; }

        public long Coin => Rig.State.Self.Qualities.CoinValue;

        public QuestStep[] Steps(long keep) =>
        [
            QuestRig.Step(0, QuestStepKind.Go, "to the vendor", place: new QuestPlace(QuestRig.HomeCell, new Vector3(89, 12, 94), "his stand"), target: File.Target),
            QuestRig.Step(1, QuestStepKind.Buy, "one " + File.Item!.Name, target: File.Target, item: File.Item, count: 1) with { KeepCoin = keep },
        ];

        public (QuestRun Run, ScenarioStatus Status) Run(QuestRun run) => W.Run(run, Shops.Pump);
    }

    [Fact]
    public void A_compiled_buy_that_dips_into_the_orders_reserve_is_paid_and_warned()
    {
        var c = new Counter();

        var (run, status) = c.Run(c.W.Start(Errand(ErrandCompiler.KeyPrefix + "g5.1", c.Steps(keep: 600)))); // 1,500 less the 600 kept leaves 900, short of 1,000: the owner's ruling 5 pays it

        Assert.True(status == ScenarioStatus.Succeeded, run.Failure + "\n" + c.W.Dump);
        Assert.Equal((1, (long)(Counter.ShopCoins - Counter.ShopPrice)), (c.Shops.Buys, c.Coin));
        var warning = Assert.Single(run.Warnings);
        Assert.Equal(1, warning.Step);
        Assert.StartsWith(CheckedBuy.PurseReserve + ": ", warning.Warning, StringComparison.Ordinal);
        Assert.Contains($"the coin before {Counter.ShopCoins}", warning.Warning, StringComparison.Ordinal);
        Assert.Contains($"the cost {Counter.ShopPrice}", warning.Warning, StringComparison.Ordinal);
        Assert.Contains("the reserve 600", warning.Warning, StringComparison.Ordinal);
    }

    [Fact]
    public void A_compiled_buy_within_its_reserve_is_paid()
    {
        var c = new Counter();

        var (run, status) = c.Run(c.W.Start(Errand(ErrandCompiler.KeyPrefix + "g5.2", c.Steps(keep: 500)))); // 1,500 less 500 leaves 1,000: enough

        Assert.True(status == ScenarioStatus.Succeeded, run.Failure + "\n" + c.W.Dump);
        Assert.Equal((1, (long)(Counter.ShopCoins - Counter.ShopPrice)), (c.Shops.Buys, c.Coin));
        Assert.Contains(" timer=none ok=yes fail=none", run.VerdictFields(), StringComparison.Ordinal);
        Assert.Empty(run.Warnings);
        Assert.DoesNotContain("warnings=", run.VerdictFields(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_compiled_buy_the_purse_cannot_pay_is_still_refused_purse_short_and_nothing_is_sent()
    {
        var c = new Counter();
        var steps = c.Steps(keep: 600);
        steps[1] = steps[1] with { Count = 2 }; // 2,000: more than the 1,500 held

        var (run, status) = c.Run(c.W.Start(Errand(ErrandCompiler.KeyPrefix + "g5.3", steps)));

        Assert.Equal(ScenarioStatus.Failed, status);
        Assert.Contains("fail=buy:purse-short", run.VerdictFields(), StringComparison.Ordinal);
        Assert.Equal((0, (long)Counter.ShopCoins), (c.Shops.Buys, c.Coin));
        Assert.Empty(run.Warnings);
    }

    [Fact]
    public void A_catalog_buy_reads_no_reserve()
    {
        var c = new Counter();
        var quest = QuestRig.Quest("test-keep", new QuestDone(null, null, c.File.Item), null, c.Steps(keep: 600)); // not compiled: a keep on its step is not read

        var (run, status) = c.Run(new QuestRun(c.W.Context, quest, JourneyPlans.FromHome, null));

        Assert.True(status == ScenarioStatus.Succeeded, run.Failure + "\n" + c.W.Dump);
        Assert.Equal((1, (long)(Counter.ShopCoins - Counter.ShopPrice)), (c.Shops.Buys, c.Coin)); // the 600 was spent into: no reserve
    }

    /// <summary>
    /// The station's own town trip read of a compiled go to a vendor behind a door that opens only by its lever (lever-doors.json's door, a vendor its behind list names, read from the catalogs) stops by the door, as the take's
    /// <see cref="Kinds.Go.Reach"/> refuses it: the candidate carries his guid. The character's level is a placeholder above every hop's floor; her book holds the recall, so the walked list is the vendor and the hops out.
    /// </summary>
    [Fact]
    public void A_compiled_go_to_a_vendor_behind_a_lever_door_stops_by_the_door_at_the_stations_own_trip_read()
    {
        var door = LeverDoors.Default.Doors[0];
        var vendor = PlaceStands.Vendors.First(v => v.Stand is not null && door.Behind.Contains(v.Guid));
        var item = new ErrandItem("g9.1", "go", ["npc", vendor.Key], "go npc " + vendor.Key);
        var quest = ErrandCompiler.Compile(ErrandCompiler.KeyPrefix + "g9.1", "order g9", Here, [(item, [Kinds.Go.ToStand(vendor.Stand!, "to " + vendor.Name)])], DateTimeOffset.UnixEpoch).Quest;
        var step = quest.Steps[0];
        var routes = Lifestone.Client.Session.Travel.TravelRoutes.Default;
        var input = new TownTripInput(routes.StartPlace, 50, KnowsLifestoneRecall: true, HomeIsTravelStart: true);

        var candidate = QuestRun.TripCandidate(quest, step, step.Place!, routes);
        Assert.Equal(vendor.Guid, candidate.Vendor.Guid);
        var choice = TownNetworkTrip.Choose([candidate], input, routes, LeverDoors.Default);
        Assert.Null(choice.Chosen);
        Assert.Equal("TODO(door-lever)", choice.Stop); // the station stops go:town-network with this stop and the verdict below
        Assert.Equal("lever-door:" + door.Key, choice.Verdicts[0].Refusal);

        var catalog = quest with { Compiled = false }; // a catalog quest's go is read as before: its portals alone
        Assert.Equal(0u, QuestRun.TripCandidate(catalog, step, step.Place!, routes).Vendor.Guid);
    }
}
