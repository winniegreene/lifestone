using Lifestone.Client.Session.Actions;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Net.Diagnostics;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>What the hands hold by the character's role (<see cref="RoleHands"/>, <see cref="HandsRun"/>) against ACE's own rules for the hands (<see cref="HandsServer"/>).</summary>
public sealed partial class RoleHandsTests
{
    [Fact]
    public void A_swordsmans_starter_gear_goes_from_the_pack_to_his_hands_and_the_wand_stays()
    {
        var w = new World();
        w.Hands.Give(HandItem.TrainingWand);
        var dirk = w.Hands.Give(HandItem.TrainingDirk);
        var shield = w.Hands.Give(HandItem.RoundShield);
        Assert.False(RoleHands.Armed(w.State));

        var run = new HandsRun();
        Assert.Equal(HandsStatus.Done, w.Run(run));

        Assert.Equal(["read:Round Shield", "read:Training Dirk"], w.Hands.Ops.Take(2).Order());
        Assert.Equal(["wield:Training Dirk", "wield:Round Shield"], w.Hands.Ops.Skip(2));
        Assert.True(RoleHands.Armed(w.State));
        Assert.Equal(CombatMode.Melee, RoleHands.FightMode(w.State.Policy.Role));
        Assert.True(run.Changed);
        Assert.Null(run.Gap);
        Assert.Equal(dirk, w.State.Self.Inventory.EquippedAt((uint)EquipMask.MeleeWeapon));
        Assert.Equal(shield, w.State.Self.Inventory.EquippedAt((uint)EquipMask.Shield));
        Assert.StartsWith("the hands hold 'Training Dirk' and 'Round Shield': wield the weapon 'Training Dirk'", run.Why, StringComparison.Ordinal);
        Assert.Contains("damage 5 to 10, weapon time 25, swung at x0.88: 6.6", run.Why, StringComparison.Ordinal);
        Assert.Contains("armour level 20, burden 690", run.Why, StringComparison.Ordinal);

        // Again: the hands are right, so nothing is asked of the server.
        w.Hands.Ops.Clear();
        run = new HandsRun();
        Assert.Equal(HandsStatus.Done, w.Run(run));
        Assert.Empty(w.Hands.Ops);
        Assert.False(run.Changed);
        Assert.Contains("nothing to do", run.Why, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(CombatModes.Magic, true)]
    [InlineData(CombatModes.NonCombat, false)]
    public void A_wand_in_his_hand_goes_to_the_pack_first_in_peace(int mode, bool asksPeace)
    {
        var w = new World();
        w.Hands.Give(HandItem.TrainingDirk);
        w.Hands.Give(HandItem.RoundShield);
        w.Hands.Wear(HandItem.TrainingWand);
        w.R.CombatModeIs(mode);

        Assert.Equal(HandsStatus.Done, w.Run(new HandsRun()));

        string[] peace = asksPeace ? ["mode:1"] : [];
        Assert.Equal([.. peace, "pack:Training Wand", "wield:Training Dirk", "wield:Round Shield"], w.Hands.Ops.Where(o => !o.StartsWith("read:", StringComparison.Ordinal)));
        Assert.Equal(CombatModes.NonCombat, w.State.Self.Qualities.CombatMode);
    }

    /// <summary>
    /// The better weapon takes the worse one's place and stays, with the buff bot's Blood Drinker and Swift Killer on him or without (SELECT stat_Mod_Key, stat_Mod_Val FROM ace_world.spell WHERE id IN (5996, 6030): key 360 +22 and key 361 -70).
    /// The server folds them into the weapon in the hand alone.
    /// </summary>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(22, -70)]
    public void The_better_weapon_takes_the_worse_ones_place_and_stays(int damage, int time)
    {
        var w = new World();
        w.Auras(damage, time);
        w.Hands.Wear(HandItem.TrainingDirk);
        w.Hands.Wear(HandItem.RoundShield);
        w.Hands.Give(HandItem.AcademyDirk);

        var run = new HandsRun();
        Assert.Equal(HandsStatus.Done, w.Run(run));
        Assert.Equal(["pack:Training Dirk", "wield:Academy Dirk"], w.Changes);
        Assert.StartsWith("the hands hold 'Academy Dirk' and 'Round Shield'", run.Why, StringComparison.Ordinal);

        w.Hands.Ops.Clear();
        Assert.Equal(HandsStatus.Done, w.Run(new HandsRun()));
        Assert.Empty(w.Changes);
    }

    /// <summary>
    /// SELECT object_Id, type, value FROM ace_world.weenie_properties_int WHERE object_Id IN (4191, 12750, 46088) AND type IN (47, 48, 353): the Flaming Cestus and the Academy Dirk are of his skill, the Atlan Sword has no
    /// WeaponType (353), and it thrusts and slashes (47) as the Isparian Staff does.
    /// </summary>
    [Theory]
    [InlineData("Flaming Cestus", 1, 20, true, false)] // hits harder, and is no sword
    [InlineData("Flaming Cestus", 1, 20, false, true)] // before bare hands
    [InlineData("Jambiya", 6, 20, true, false)] // a dagger his Academy did not make
    [InlineData("Isparian Staff", null, 20, true, false)]
    [InlineData("Broad Sword", 2, 20, true, true)]
    [InlineData("Broad Sword", 2, 10, true, false)]
    [InlineData("Atlan Sword", null, 20, true, true)]
    public void A_sword_or_his_own_dirk_goes_before_any_other_weapon(string found, int? kind, int damage, bool hasDirk, bool taken)
    {
        var w = new World();
        var dirk = hasDirk ? w.Hands.Give(HandItem.AcademyDirk) : 0;
        var other = w.Hands.Give(new HandItem(found, 1, 0x1, EquipMask.MeleeWeapon, 100, (uint)damage, 15, 44) { Ints = kind is { } k ? new Dictionary<uint, int> { [353] = k } : [] });

        var run = new HandsRun();
        Assert.Equal(HandsStatus.Done, w.Run(run));

        Assert.Equal(taken ? found : "Academy Dirk", w.Hands.Hands);
        uint[] keeps = [.. taken ? [other] : Array.Empty<uint>(), .. hasDirk ? [dirk] : Array.Empty<uint>()];
        Assert.Equal(keeps, RoleHands.Keeps(w.State).Keys); // his own dirk stays for good, and the sale may take the rest
        Assert.Equal(kind != 2 && found != "Atlan Sword", run.Why.Contains("no sword", StringComparison.Ordinal));
    }

    [Fact]
    public void A_weapon_he_may_not_wield_is_passed_over_by_name()
    {
        var w = new World();
        w.Hands.Give(HandItem.TrainingDirk);
        w.Hands.Give(HandItem.TrainingDirk with { Name = "Light Sword", Damage = 40, Skill = 45 }); // Light Weapons
        w.Hands.Give(HandItem.TrainingDirk with { Name = "Great Sword", Damage = 60, Valid = EquipMask.TwoHanded, Skill = 41 }); // Two Handed Combat
        w.Hands.Give(HandItem.TrainingDirk with { Name = "Knight's Sword", Damage = 50, Ints = new Dictionary<uint, int> { [158] = 2, [159] = 44, [160] = 250 } }); // a RawSkill requirement on Heavy Weapons

        var run = new HandsRun();
        Assert.Equal(HandsStatus.Done, w.Run(run));

        Assert.Equal("Training Dirk", w.Hands.Hands);
        Assert.DoesNotContain("Light Sword", run.Why, StringComparison.Ordinal);
        Assert.DoesNotContain("Great Sword", run.Why, StringComparison.Ordinal);
        Assert.Contains("passed over: 'Knight's Sword' 0x", run.Why, StringComparison.Ordinal);
        Assert.Contains("250", run.Why, StringComparison.Ordinal);
        Assert.Contains("no shield is held", run.Why, StringComparison.Ordinal);
        Assert.Null(run.Gap); // he holds none, so none is missing from his hands
    }

    [Fact]
    public void What_the_server_refuses_is_passed_over_and_the_next_best_goes_on()
    {
        var w = new World();
        w.Hands.Give(HandItem.TrainingDirk);
        w.Hands.Give(HandItem.AcademyDirk);
        w.Hands.Give(HandItem.RoundShield);
        w.Hands.Refuses.UnionWith(["Academy Dirk", "Round Shield"]);

        var run = new HandsRun();
        Assert.Equal(HandsStatus.Done, w.Run(run));

        Assert.Equal(["refused:Academy Dirk", "wield:Training Dirk", "refused:Round Shield"], w.Changes);
        Assert.Contains("'Academy Dirk' 0x", run.Why, StringComparison.Ordinal);
        Assert.StartsWith("shield: no shield is held that it can wield; passed over: 'Round Shield' 0x", run.Gap, StringComparison.Ordinal);
        Assert.Contains("was not put on", run.Gap, StringComparison.Ordinal);
    }

    private static readonly HandItem HerosDirk = HandItem.AcademyDirk with { Name = "Hero's Dirk", Ints = new Dictionary<uint, int> { [158] = 7, [160] = 100 } }; // WieldRequirement.Level (ACE WieldRequirement.cs)
    private static readonly HandItem HerosShield = HandItem.RoundShield with { Name = "Hero's Shield", Ints = HerosDirk.Ints };

    private static readonly Dictionary<string, HandItem> ByWord = new()
    {
        ["dirk"] = HandItem.TrainingDirk, ["better dirk"] = HandItem.AcademyDirk, ["shield"] = HandItem.RoundShield, ["wand"] = HandItem.TrainingWand, ["hero's dirk"] = HerosDirk, ["hero's shield"] = HerosShield,
    };

    /// <summary>What the autopilot asks at each known state and before each station, and a fight before it begins. A piece the server refused is still missing.</summary>
    [Theory] // his hands, his pack; the weapon and the shield that are missing
    [InlineData("", "", null, null)] // he fights with his fists
    [InlineData("dirk, shield", "better dirk", null, null)]
    [InlineData("", "dirk, shield", "Training Dirk", "Round Shield")]
    [InlineData("wand", "dirk, shield", "Training Dirk", "Round Shield")] // a swap for a cast that was cut
    [InlineData("shield", "dirk", "Training Dirk", null)]
    [InlineData("dirk", "shield", null, "Round Shield")]
    [InlineData("", "hero's dirk, hero's shield", null, null)] // he may not wield them
    public void What_an_empty_hand_could_hold_is_missing_until_it_is_there(string inHand, string inPack, string? weapon, string? shield)
    {
        var w = new World();
        var (hands, pack) = (Items(inHand), Items(inPack));
        hands.ForEach(i => w.Hands.Wear(i));
        pack.ForEach(i => w.Hands.Give(i));
        w.Hands.Refuses.UnionWith(pack.Select(i => i.Name));
        w.Run(new HandsRun());
        var refused = RoleHands.Missing(w.State);
        w.Hands.Refuses.Clear();
        w.Run(new HandsRun());

        Assert.Equal(new HandsMissing(weapon, shield), refused);
        Assert.Equal(default, RoleHands.Missing(w.State));

        static List<HandItem> Items(string words) => [.. words.Split(", ", StringSplitOptions.RemoveEmptyEntries).Select(word => ByWord[word])];
    }

    [Fact]
    public void An_unread_weapon_may_be_missing_and_a_war_mage_never_lacks_one()
    {
        var w = new World();
        w.Hands.Give(HerosDirk);
        Assert.Equal(new HandsMissing("Hero's Dirk", null), RoleHands.Missing(w.State));

        w.State.Policy = Policies.Climber();
        Assert.Equal(default, RoleHands.Missing(w.State));
    }

    /// <summary>A swap for a cast put weapon and shield away and was cut. The shield the server refuses on the way back stays on the swap's list, and the next run puts it on.</summary>
    [Fact]
    public void A_shield_the_server_refuses_stays_on_the_list_of_the_swap_that_put_it_away()
    {
        var w = new World();
        w.Hands.Wear(HandItem.AcademyDirk);
        w.Hands.Wear(HandItem.RoundShield);
        w.Hands.Give(HandItem.TrainingWand);
        var swap = CasterSwap.For(w.Actions, w.State, null, w.R.H.Log)!;
        swap.Begin(SwapDirection.In, w.Now);
        while (swap.Step(w.Now) == SwapStatus.Running)
        {
            w.R.Tick(0.1);
            w.Hands.Pump();
            w.R.Tick();
        }

        w.Hands.Refuses.Add("Round Shield");
        Assert.Equal(HandsStatus.Done, w.Run(new HandsRun()));
        Assert.Equal(("Academy Dirk", true), (w.Hands.Hands, HandsAside.Open(w.State)));

        w.Hands.Refuses.Clear();
        Assert.Equal(HandsStatus.Done, w.Run(new HandsRun()));
        Assert.Equal(("Academy Dirk + Round Shield", false), (w.Hands.Hands, HandsAside.Open(w.State)));
    }

    [Fact]
    public void With_no_weapon_of_his_he_fails_by_name_and_his_hands_are_left_as_they_are()
    {
        var w = new World();
        w.Hands.Give(HandItem.RoundShield);
        w.Hands.Wear(HandItem.TrainingWand);

        var run = new HandsRun();
        Assert.Equal(HandsStatus.Failed, w.Run(run));

        Assert.Empty(w.Changes);
        Assert.StartsWith("the hands hold 'Training Wand': weapon: no one-handed weapon of skill 44 is held", run.Why, StringComparison.Ordinal);
    }

    [Fact]
    public void An_item_that_cannot_be_read_is_named_and_never_guessed()
    {
        var w = new World();
        w.Hands.Give(HandItem.TrainingDirk);
        w.Hands.Give(HandItem.AcademyDirk);
        w.Hands.Unknown.Add("Academy Dirk");

        var run = new HandsRun();
        Assert.Equal(HandsStatus.Done, w.Run(run));

        Assert.Equal("Training Dirk", w.Hands.Hands);
        Assert.Contains("'Academy Dirk' 0x", run.Why, StringComparison.Ordinal);
        Assert.Contains("TODO(hands-unread-item)", run.Why, StringComparison.Ordinal);
    }

    [Fact]
    public void A_pinned_weapon_in_his_hand_stays_and_a_pinned_wand_in_the_way_is_named()
    {
        var w = new World();
        var dirk = w.Hands.Wear(HandItem.TrainingDirk);
        w.Hands.Give(HandItem.AcademyDirk);
        Wardrobe.For(w.State).StatePins(new HashSet<uint> { dirk }, 1);
        var run = new HandsRun();
        Assert.Equal(HandsStatus.Done, w.Run(run));
        Assert.Empty(w.Changes);
        Assert.Contains("is pinned in the hand", run.Why, StringComparison.Ordinal);

        w = new World();
        var wand = w.Hands.Wear(HandItem.TrainingWand);
        w.Hands.Give(HandItem.TrainingDirk);
        Wardrobe.For(w.State).StatePins(new HashSet<uint> { wand }, 1);
        run = new HandsRun();
        Assert.Equal(HandsStatus.Failed, w.Run(run));
        Assert.Empty(w.Changes);
        Assert.Contains($"cannot go on: 'Training Wand' 0x{wand:X8} is pinned in the hand", run.Why, StringComparison.Ordinal);
    }

    /// <summary>One free slot is enough to change both hands: what leaves one goes where the piece for it lay.</summary>
    [Fact]
    public void A_better_weapon_and_a_better_shield_go_on_with_one_free_slot()
    {
        var w = new World();
        var shield = HandItem.RoundShield with { Protections = [1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f] };
        w.Hands.Wear(HandItem.TrainingDirk);
        w.Hands.Wear(shield);
        w.Hands.Give(HandItem.AcademyDirk);
        w.Hands.Give(shield with { Name = "Kite Shield", ArmorLevel = 100 });
        while (PackView.MainPackFree(w.State) > 1)
        {
            w.Hands.Give(HandItem.TrainingWand with { Name = "Loot", ItemType = 0x80, Valid = 0 });
        }

        Assert.Equal(HandsStatus.Done, w.Run(new HandsRun()));
        Assert.Equal("Academy Dirk + Kite Shield", w.Hands.Hands);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void With_the_main_pack_full_what_leaves_his_hand_goes_to_a_side_pack_or_nothing_moves(bool sidePack)
    {
        var w = new World();
        w.Hands.Wear(HandItem.TrainingWand);
        w.Hands.Give(HandItem.TrainingDirk);
        var pack = sidePack ? w.SidePack() : 0;
        while (PackView.MainPackFree(w.State) > 0)
        {
            w.Hands.Give(HandItem.TrainingWand with { Name = "Loot", ItemType = 0x80, Valid = 0 });
        }

        var run = new HandsRun();
        var status = w.Run(run);

        if (sidePack)
        {
            Assert.Equal(HandsStatus.Done, status);
            Assert.Equal(pack, uint.Parse(w.R.H.Net.Of(FakeSendKind.PutItemInContainer).Single().Target!, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture));
            return;
        }

        Assert.Equal(HandsStatus.Failed, status);
        Assert.Empty(w.Changes);
        Assert.Contains("no pack has a free slot for 'Training Wand'", run.Why, StringComparison.Ordinal);
    }

    [Fact]
    public void A_server_that_never_answers_ends_the_run_by_name()
    {
        var w = new World();
        w.Hands.Give(HandItem.TrainingDirk);
        w.Hands.Answers = false;

        var run = new HandsRun();
        var start = w.Now;
        Assert.Equal(HandsStatus.Failed, w.Run(run, HandsRun.MaxSeconds * 3));

        Assert.True(w.Now - start <= HandsRun.MaxSeconds + 1, $"ended after {w.Now - start:0} s");
        Assert.Contains("'Training Dirk'", run.Why, StringComparison.Ordinal);
    }

    /// <summary>The sale's keep: the best weapon and shield whatever his hands hold, and no spare; nothing of a war mage's.</summary>
    [Fact]
    public void The_best_weapon_and_shield_are_kept_in_his_hands_or_not_and_a_spare_is_not()
    {
        var w = new World();
        var spare = w.Hands.Wear(HandItem.TrainingDirk);
        var best = w.Hands.Give(HandItem.AcademyDirk);
        var shield = w.Hands.Give(HandItem.RoundShield);
        w.Hands.Give(HandItem.TrainingWand);
        Assert.Equal(new[] { spare, best, shield }.Order(), RoleHands.Keeps(w.State).Keys.Order()); // none is read yet

        Wardrobe.For(w.State).StatePins(new HashSet<uint> { spare }, 1); // the best stays in the pack
        Assert.Equal(HandsStatus.Done, w.Run(new HandsRun()));
        Assert.Equal("Training Dirk + Round Shield", w.Hands.Hands);
        Assert.Equal(new[] { best, shield }.Order(), RoleHands.Keeps(w.State).Keys.Order());

        w.State.Policy = Policies.Climber();
        Assert.Empty(RoleHands.Keeps(w.State));
    }

    [Fact]
    public void A_war_mages_hands_hold_the_caster_her_own_rearm_names()
    {
        var w = new World(Policies.Climber());
        w.Hands.Give(HandItem.TrainingDirk);
        w.Hands.Give(HandItem.RoundShield);
        var run = new HandsRun();
        Assert.Equal(HandsStatus.Failed, w.Run(run));
        Assert.StartsWith("no caster to wield: ", run.Why, StringComparison.Ordinal);

        w.Hands.Give(HandItem.TrainingWand);
        run = new HandsRun();
        Assert.Equal(HandsStatus.Done, w.Run(run));
        Assert.Equal(["wield:Training Wand"], w.Hands.Ops);
        Assert.StartsWith("wield 'Training Wand' 0x", run.Why, StringComparison.Ordinal);
        Assert.EndsWith("; a caster is held now", run.Why, StringComparison.Ordinal);
        Assert.True(RoleHands.Armed(w.State));
        Assert.Equal(CombatMode.Magic, RoleHands.FightMode(w.State.Policy.Role));

        run = new HandsRun();
        Assert.Equal(HandsStatus.Done, w.Run(run));
        Assert.Equal("a caster is held already: nothing to wield", run.Why);
        Assert.False(run.Changed);
    }

    /// <summary>ACE's own numbers: a weapon's mean hit (DamageEvent.cs 431, BaseDamageMod.cs 33) times <c>GetAnimSpeed</c> (Creature_Combat.cs 510-522 @95ef426d), here with its clamps.</summary>
    [Theory]
    [InlineData(10, 25, 0.8824)]
    [InlineData(10, 15, 0.9375)]
    [InlineData(100, 0, 1.5)]
    [InlineData(200, 0, 2.0)] // 3.0 held at the most
    [InlineData(300, 0, 2.0)] // no divisor left
    [InlineData(10, 200, 0.5)] // 0.43 held at the least
    public void The_swings_speed_is_ACEs(int quickness, int time, double speed) => Assert.Equal(speed, WeaponJudge.SpeedOf(quickness, time), 4);

    /// <summary>A character in the world with the given policy (the swordsman's by default) and ACE's side of his hands.</summary>
    private sealed partial class World : IGameSessionView
    {
        public World(CharacterPolicy? policy = null)
        {
            Hands = new HandsServer(R);
            R.H.Describe(SwordsmanSheet.Description());
            State.Policy = policy ?? Policies.Swordsman();
        }

        public WorldActionRig R { get; } = new();

        public HandsServer Hands { get; }

        public double Now => R.H.R.Clock.Now;

        public GameState State => R.H.State;

        public IEventBus Events => R.H.R.Bus;

        public IActionApi Actions => R.Api;

        public PlayerTools Tools => R.Api.Tools;

        public SessionClock Clock => R.H.R.Clock;

        public ActionLog ActionLog => R.H.ActionLog;

        public LinkStats Link => default;

        /// <summary>What the server was asked but to read.</summary>
        public IEnumerable<string> Changes => Hands.Ops.Where(o => !o.StartsWith("read:", StringComparison.Ordinal));

        public void Auras(int damage, int time)
        {
            Hands.Auras = (damage, time);
            const uint IntAdditive = 0x8000 | 0x4;
            R.Server((p, s) => AceM3Writers.MagicUpdateMultipleEnchantments(p, s,
            [
                new AceEnchantment(5996, 1, 1, 0, 400, 0, 3600, p, 0f, 0f, 0.0, IntAdditive, 360, damage, 0),
                new AceEnchantment(6030, 1, 2, 0, 400, 0, 3600, p, 0f, 0f, 0.0, IntAdditive, 361, time, 0),
            ]));
        }

        public uint SidePack()
        {
            const uint Pack = 0x8000B001;
            var basis = ReducerHarness.Create(Pack, ReducerHarness.Stamps(), null, name: "Sack", itemType: 0x200);
            R.H.R.Reducer.OnCreateObject(
                R.H.R.Context,
                basis with { Weenie = basis.Weenie with { Header = WeenieHeaderFlags.Container | WeenieHeaderFlags.ItemsCapacity, ContainerId = WorldActionRig.Player, ItemsCapacity = 24 } },
                isUpdate: false);
            R.Server((p, s) => AceM3Writers.PutObjInContainer(p, s, Pack, p, 0, 1));
            return Pack;
        }

        public HandsStatus Run(HandsRun run, double maxSeconds = 120)
        {
            var end = Now + maxSeconds;
            var status = HandsStatus.Running;
            while (status == HandsStatus.Running && Now < end)
            {
                R.Tick(0.1);
                Hands.Pump();
                R.Tick();
                status = run.Step(this, Now);
            }

            return status;
        }
    }
}
