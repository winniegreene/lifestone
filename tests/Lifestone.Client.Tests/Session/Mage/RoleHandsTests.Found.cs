using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Dat;
using Lifestone.Data.Tests;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Mage;

/// <content>The weapons on a corpse: what the shared corpse read and plan of the hunt and of a quest's kills make of one (<see cref="RoleHands.JudgeFound"/>).</content>
public sealed partial class RoleHandsTests
{
    private const uint Corpse = 0x80000201;

    /// <summary>The floors of the ground he hunts, which no weapon here reaches.</summary>
    private static readonly MageLootRules Floors = new(new MageLootThresholds { MinPayout = 8750, MinPayoutPerBurden = 10, LoadLinePercent = 100 });

    /// <summary>
    /// He takes a sword that fells his creatures faster than what he holds, whatever it sells for, and one that is as fast when he holds no sword. One he may not wield now stays, and so does what is no sword of his skill.
    /// </summary>
    [Theory]
    [InlineData("Academy Dirk", "Broad Sword", 2, 44, 30, 15, 0, true, "damage 15 to 30")]
    [InlineData("Academy Dirk", "Broad Sword", 2, 44, 30, 200, 0, false, "'Academy Dirk': damage 9 to 18")] // it hits harder and swings slower
    [InlineData("Academy Dirk", "Broad Sword", 2, 44, 18, 15, 0, false, "'Academy Dirk'")]
    [InlineData("Flaming Cestus", "Broad Sword", 2, 44, 20, 15, 0, true, "'Flaming Cestus'")]
    [InlineData("Flaming Cestus", "Broad Sword", 2, 44, 4, 200, 0, true, "'Flaming Cestus'")] // weaker and slower, and a sword all the same
    [InlineData("Flaming Cestus", "Broad Sword", 2, 44, 60, 15, 250, false, "250")]
    [InlineData("Academy Dirk", "Atlan Sword", null, 44, 60, 15, 0, true, "damage 30 to 60")] // the world's data names no kind for it
    [InlineData("Academy Dirk", "Broad Sword", 2, 44, 60, 15, 250, false, "250")]
    [InlineData("Academy Dirk", "Nekode", 1, 44, 60, 15, 0, false, "no sword")]
    [InlineData("Academy Dirk", "Kaskara", 2, 45, 60, 15, 0, false, "")] // Light Weapons: not his to judge
    [InlineData(null, "Broad Sword", 2, 44, 10, 50, 0, true, "no weapon is held")]
    public void A_sword_on_a_corpse_is_taken_for_what_it_does_in_his_hand(string? held, string name, int? kind, int skill, int damage, int time, int raw, bool taken, string why)
    {
        var w = new World();
        if (held is not null)
        {
            w.Hands.Wear(held == HandItem.AcademyDirk.Name ? HandItem.AcademyDirk : new HandItem(held, 4191, 0x1, EquipMask.MeleeWeapon, 100, 20, 15, 44) { Ints = new Dictionary<uint, int> { [353] = 1 } });
            Assert.Equal(HandsStatus.Done, w.Run(new HandsRun())); // it is read
        }

        var ints = new Dictionary<uint, int>();
        if (kind is { } k)
        {
            ints[353] = k;
        }

        if (raw > 0)
        {
            (ints[158], ints[159], ints[160]) = (2, 44, raw);
        }

        var find = w.OnACorpse(new HandItem(name, 1, 0x1, EquipMask.MeleeWeapon, 100, (uint)damage, (uint)time, (uint)skill) { Ints = ints, Value = 10 });

        var plan = w.Plan();

        Assert.Equal(taken ? [find] : [], plan.Kept);
        Assert.Equal(taken ? [find] : [], plan.WearCandidates); // it is looked at again before the corpse is closed
        var line = Assert.Single(plan.DecisionLines());
        Assert.Contains(why, line, StringComparison.Ordinal);
        Assert.Equal(why.Length > 0, line.Contains("for the hands: ", StringComparison.Ordinal));
    }

    /// <summary>What a hand of his cannot swing is not asked for: a two-handed sword, a bow, a war mage's find.</summary>
    [Theory]
    [InlineData("swordsman", 0x1u, (uint)EquipMask.TwoHanded)]
    [InlineData("swordsman", 0x100u, (uint)EquipMask.MissileWeapon)]
    [InlineData("war mage", 0x1u, (uint)EquipMask.MeleeWeapon)]
    public void Only_a_one_handed_weapon_is_read_for_his_hands_and_none_for_a_war_mages(string who, uint type, uint where)
    {
        var w = new World(who == "war mage" ? Policies.Climber() : null);
        w.OnACorpse(new HandItem("Great Sword", 1, type, (EquipMask)where, 100, 60, 15, 44) { Ints = new Dictionary<uint, int> { [353] = 2 }, Value = 10 }, asks: false);

        Assert.Empty(w.Plan().Kept);
        Assert.DoesNotContain("read:Great Sword", w.Hands.Ops);
    }

    /// <summary>With <c>found_weapons</c> off a weapon on a corpse is loot like any other, and a better one in the pack waits for the hands' next filling.</summary>
    [Theory]
    [InlineData(null, true)]
    [InlineData("on", true)]
    [InlineData("off", false)]
    public void His_file_says_whether_a_corpses_weapons_are_for_his_hands(string? word, bool taken)
    {
        var text = $"[Settings]\nplays_as = fighter\n{(word is null ? string.Empty : $"found_weapons = {word}\n")}";
        var file = AutopilotSettingsFile.Parse(text);
        Assert.Empty(file.Problems);
        Assert.Equal(word is not null, AutopilotSettingsFile.Write(text, file.Settings).Contains($"\nfound_weapons = {word}\n", StringComparison.Ordinal));
        var w = new World(CharacterPolicy.Of(file.Settings));
        w.Hands.Wear(HandItem.AcademyDirk);
        Assert.Equal(HandsStatus.Done, w.Run(new HandsRun()));

        var find = w.OnACorpse(new HandItem("Broad Sword", 1, 0x1, EquipMask.MeleeWeapon, 100, 30, 15, 44) { Ints = new Dictionary<uint, int> { [353] = 2 }, Value = 10 }, asks: taken);

        Assert.Equal(taken ? [find] : [], w.Plan().Kept);
        w.TakesFromTheCorpse(find);
        w.Reads(find);
        Assert.Equal(taken ? find : null, RoleHands.BetterInPack(w.State)?.Guid);
    }

    /// <summary>A better sword and a better shield in the pack are for his hands, the sword first; once the sword was tried and stayed in the pack, the shield is named, and with both tried nothing.</summary>
    [Fact]
    public void A_sword_that_stayed_in_the_pack_does_not_hide_a_better_shield()
    {
        var w = new World();
        w.R.H.Describe(SwordsmanSheet.At(20)); // his Shield skill caps what a shield counts, and the first sheet has none
        w.Hands.Wear(HandItem.AcademyDirk);
        w.Hands.Wear(SwordsmanSheet.Shield with { ArmorLevel = 1 });
        Assert.Equal(HandsStatus.Done, w.Run(new HandsRun()));
        var sword = w.Hands.Give(new HandItem("Broad Sword", 1, 0x1, EquipMask.MeleeWeapon, 100, 30, 15, 44) { Ints = new Dictionary<uint, int> { [353] = 2 }, Value = 10 });
        var shield = w.Hands.Give(SwordsmanSheet.Shield with { Name = "Superior Shield", Wcid = 1457, ArmorLevel = 120 });
        w.Reads(sword);
        w.R.Tick(1);
        w.Reads(shield);

        Assert.Equal(sword, RoleHands.BetterInPack(w.State)?.Guid);
        Assert.Equal(shield, RoleHands.BetterInPack(w.State, new HashSet<uint> { sword })?.Guid);
        Assert.Null(RoleHands.BetterInPack(w.State, new HashSet<uint> { sword, shield }));
    }

    /// <summary>
    /// Two broad swords that hit alike, one of them with fire: nothing sets them apart until the ground's creatures do. SELECT object_Id, type, value FROM ace_world.weenie_properties_int WHERE object_Id IN (31133, 31115).
    /// </summary>
    [RequiresDatsFact]
    public void The_creatures_of_his_ground_decide_between_two_swords()
    {
        using var dats = DatSet.Open();
        var w = new World();
        var sword = new HandItem("Broad Sword", 31133, 0x1, EquipMask.MeleeWeapon, 100, 20, 50, 44) { Ints = new Dictionary<uint, int> { [47] = 6, [353] = 2 }, Value = 10 };
        w.Hands.Wear(sword);
        Assert.Equal(HandsStatus.Done, w.Run(new HandsRun()));
        var find = w.OnACorpse(sword with { Name = "Flaming Broad Sword", Wcid = 31115, DamageType = 0x10 });
        Assert.Empty(w.Plan().Kept);

        WeaponWorth.For(w.State).On(GroundCatalog.Get("tusker-lodge"), dats, SkillTableData.Load(dats));
        var plan = w.Plan();

        Assert.Equal([find], plan.Kept);
        Assert.Matches(@"for the hands: a kill here in [\d.]+ s; damage 10 to 20, .*; 'Broad Sword': a kill here in [\d.]+ s; ", Assert.Single(plan.DecisionLines()));

        w.TakesFromTheCorpse(find);
        Assert.Equal(find, RoleHands.BetterInPack(w.State)?.Guid);
        Assert.Equal(HandsStatus.Done, w.Run(new HandsRun()));
        Assert.Equal("Flaming Broad Sword", w.Hands.Hands);
        Assert.Null(RoleHands.BetterInPack(w.State));
    }

    /// <summary>The server shows each weapon less in the hand than his auras promise of it in the pack, so the other one always looks better. They do not change places until the run's time is up.</summary>
    [Fact]
    public void Two_weapons_that_read_worse_in_the_hand_are_each_put_on_once()
    {
        var w = new World();
        w.Auras(22, 0);
        w.Hands.Auras = default;
        w.Hands.Wear(HandItem.AcademyDirk);
        w.Hands.Give(new HandItem("Broad Sword", 1, 0x1, EquipMask.MeleeWeapon, 100, 17, 15, 44) { Ints = new Dictionary<uint, int> { [353] = 2 } });

        var run = new HandsRun();
        Assert.Equal(HandsStatus.Done, w.Run(run));

        Assert.All(w.Changes.CountBy(o => o), o => Assert.True(o.Value <= 2 && (o.Value == 1 || o.Key.StartsWith("pack:", StringComparison.Ordinal)), $"{o.Value} times {o.Key}"));
        Assert.Contains("was put on and reads worse in the hand", run.Why, StringComparison.Ordinal);
    }

    private sealed partial class World
    {
        private HandItem? _find;

        /// <summary>An item on a corpse that lies open before him, read when his loot asks for that.</summary>
        public uint OnACorpse(HandItem item, bool asks = true)
        {
            R.H.R.Reducer.OnCreateObject(R.H.R.Context, ReducerHarness.Create(Corpse, ReducerHarness.Stamps(), null, name: "Corpse of Tusker"), isUpdate: false);
            var find = Hands.Next;
            R.Server((p, s) => AceM3Writers.ViewContents(p, s, Corpse, [(find, 0u)]));
            Assert.Equal(find, Hands.Give(_find = item, Corpse)); // ACE describes what is in it after the view
            Assert.True(State.Objects.TryGet(find, out var o) && !State.Self.Inventory.Find(find).Held);
            Assert.Equal(asks, MageLootRules.NeedsGearRead(State, o!));
            if (asks)
            {
                Reads(find);
                Assert.False(MageLootRules.NeedsGearRead(State, o!));
            }

            return find;
        }

        public void Reads(uint item)
        {
            R.Api.Identify(item, ActionSource.Automation);
            R.Tick();
            Hands.Pump();
            R.Tick();
        }

        /// <summary>The corpse as the hunt's loot and a quest's both read it.</summary>
        public MageLootPlan Plan(Func<SelfEquipJudge>? wear = null)
        {
            var items = Floors.ReadCorpse(State, State.Containers.Viewed!, wear ?? (() => throw new InvalidOperationException("no weapon is judged as a wear")));
            return Floors.Plan("Corpse of Tusker", "Hazzard", items, burden: 0, capacity: 20000, freeSlots: 10);
        }

        public void TakesFromTheCorpse(uint find)
        {
            R.Server((p, s) => AceM3Writers.PutObjInContainer(p, s, find, p, 0, 0));
            Hands.Takes(find, _find!);
        }
    }
}
