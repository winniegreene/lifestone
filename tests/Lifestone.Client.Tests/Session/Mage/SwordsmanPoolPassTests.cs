using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Net.Messages;
using Lifestone.Tests.Shared.Net;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// When the swordsman's own pass begins and what it casts (docs/hazzard.md, "His own buffs"): what the mana at hand pays for, the most useful line first, nothing for a piece that carries the line by itself, and no point of stamina. An
/// armour line of level n costs 10n mana at the shield and 2n more on himself for each piece of clothing, as levels I to IV do in the retail spell table.
/// </summary>
public sealed class SwordsmanPoolPassTests(ITestOutputHelper output)
{
    private const string Impenetrability = SwordsmanPassRig.Impen, BludgeonBane = "Bludgeon Bane", BladeBane = "Blade Bane";
    private const uint Slash = 0x1, Bludgeon = 0x4;
    private const string Armed = "Academy Dirk + Round Shield";

    /// <summary>The five plate pieces, each with Impenetrability II of its own (spell 1482) while it has mana.</summary>
    private static readonly IReadOnlyList<HandItem> Plate = [.. SwordsmanSheet.Worn.Take(5)];

    /// <summary>Weenie 1457's armour level and its own Impenetrability IV (spell 1484), with the round shield's protections.</summary>
    private static readonly HandItem StrongShield = SwordsmanSheet.Shield with { Name = "Superior Shield", Wcid = 1457, ArmorLevel = 120, Spells = [1484], Ints = new Dictionary<uint, int> { [107] = 1000, [108] = 1000 } };

    /// <summary>His rig with <paramref name="mana"/> of <paramref name="max"/> mana, which come back as the server gives them, skills that land every line, and the lines of <paramref name="book"/> each at one level.</summary>
    private static SwordsmanPassRig Rig(uint mana, uint max, (string Line, int Level)[] book, IReadOnlyList<HandItem>? worn = null, HandItem? shield = null, uint ground = 0)
    {
        var sheet = new WorldActionRig();
        var created = SwordsmanSheet.Description(level: 5);
        uint[] magic = [MageTemplate.ItemEnchantment, MageTemplate.LifeMagic, MageTemplate.CreatureEnchantment, FighterTemplate.Shield];
        sheet.H.Describe(created with
        {
            Attributes = [.. created.Attributes.Select(a => a.Id == MageTemplate.Self ? a with { Start = max } : a)],
            Skills = [.. created.Skills.Where(s => !magic.Contains(s.Id)), .. magic.Select(s => new SkillDesc(s, 600, 1, SkillRules.SpecializedClass, 0, 10, 0, 0))],
        });
        var lines = CharacterRole.Fighter.Buffs;
        uint[] known = [.. book.Select(b => lines.LineNamed(b.Line)!.Spells[b.Level - 1].Id)];
        var retail = ScriptedCaster.BuildTable([.. lines.Lines]).ToDictionary(s => s.Key, s => s.Value.ManaMod == 0 ? s.Value : s.Value with { ManaMod = s.Value.BaseMana / 5 });
        var t = new SwordsmanPassRig(sheet.H.State.Self.Qualities, retail, known, worn ?? Plate, shield) { Options = new BuffOptions { GroundDamageTypes = ground, DriverUnattended = true } };
        (t.Caster.CeilingCost, t.Caster.ManaRegenPerSecond, t.Caster.StaminaRegenPerSecond) = (true, SwordsmanPassRig.ManaBack, 0);
        t.Caster.SetVitals(mana, Stamina(t).Max);
        return t;
    }

    private static uint Mana(SwordsmanPassRig t) => t.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxMana, out var mana, out _) ? mana : 0;

    private static (uint Now, uint Max) Stamina(SwordsmanPassRig t) => t.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxStamina, out var now, out var max) ? (now, max) : default;

    /// <summary>What he cast and paid, in order.</summary>
    private static List<(string Line, int Mana)> Casts(SwordsmanPassRig t) => [.. t.Caster.Charged.Select(c => (SwordsmanPassRig.LineOf(c.Spell)!.Name, (int)c.Cost))];

    private static bool Due(SwordsmanPassRig t) => t.Pass().RebuffDue(t.Now, 300).Count > 0;

    /// <summary>Five lines are due for 140 mana and his full pool is 60. He casts the most useful line and the most useful one the rest pays for, and goes on. While the pool fills no pass begins and his hands stay as they are.</summary>
    [Fact]
    public void A_pool_that_pays_for_two_of_five_lines_casts_two_and_the_next_pass_begins_once_it_is_full()
    {
        var t = Rig(mana: 60, max: 60, [(Impenetrability, 2), (BludgeonBane, 2), (BladeBane, 2)]); // the plate carries Impenetrability II, so that line is due at the shield alone

        Assert.Equal(BuffStatus.Done, t.Run(t.Pass()));

        Assert.Equal([(Impenetrability, 20), (BludgeonBane, 40)], Casts(t));
        Assert.Equal((Armed, true, 8), (t.Hands.Hands, HandsAside.Of(t.State).ManaSpent, t.Moves.Count));

        while (Mana(t) < 60)
        {
            Assert.False(Due(t), "a line is due with " + Mana(t) + " of 60 mana");
            Assert.Null(t.Pass().NextRebuffIn(t.Now, 300));
            Assert.Equal(BuffStatus.Done, t.Run(t.Pass())); // whoever begins one now
            t.Tick(20);
        }

        Assert.Equal((2, 8), (Casts(t).Count, t.Moves.Count));
        Assert.True(Due(t));
        t.Run(t.Pass());
        Assert.Equal((4, 16), (Casts(t).Count, t.Moves.Count));

        Assert.True(t.While(_ => !Due(t), 300)); // the last line costs 20: the pass begins when the mana pays for it
        Assert.Equal(20u, Mana(t));
        var begun = t.Now;
        t.Run(t.Pass());
        Assert.InRange(t.Now - begun, 0, 5); // two swaps and one cast: no wait for a price above the server's
        output.WriteLine(string.Join(", ", Casts(t)));
        Assert.Equal([(BladeBane, 20), (BladeBane, 40), (BludgeonBane, 20), (BludgeonBane, 40), (Impenetrability, 20)], Casts(t).Order());
        Assert.False(Due(t));
        Assert.False(HandsAside.Of(t.State).ManaSpent);
    }

    /// <summary>
    /// Three lines run out while his mana is short. Each is cast as soon as the mana pays for it alone, the one at the shield (20) while the one on what he wears (40) still waits, and no pass waits for the price of all three or for a full
    /// pool. A line that was never cast still waits for that.
    /// </summary>
    [Fact]
    public void A_line_that_has_run_out_is_cast_as_soon_as_the_mana_pays_for_it_alone()
    {
        var t = Rig(mana: 100, max: 100, [(Impenetrability, 2), (BludgeonBane, 2)]);
        t.Run(t.Pass());
        Assert.Equal(80, Casts(t).Sum(c => c.Mana)); // the shield's two at 20 and one on himself at 40
        var first = Casts(t).Count;
        Assert.True(t.While(_ => Mana(t) < 100, 600));
        t.Tick(1_800); // a line stands 1,800 s
        t.State.Self.Spellbook.Learn(CharacterRole.Fighter.Buffs.LineNamed(BladeBane)!.Spells[1].Id);
        t.Caster.SetVitals(33, Stamina(t).Max);

        Assert.True(Due(t));
        t.Run(t.Pass());

        Assert.Equal([20], Casts(t).Skip(first).Select(c => c.Mana));
        Assert.True(HandsAside.Of(t.State).ManaSpent);
        var spent = new List<uint>();
        while (Casts(t).Count < first + 3)
        {
            Assert.True(t.While(_ => !Due(t), 300));
            spent.Add(Mana(t));
            t.Run(t.Pass());
        }

        Assert.Equal([20u, 40u], spent);
        Assert.DoesNotContain(BladeBane, Casts(t).Select(c => c.Line));
        Assert.Equal(Armed, t.Hands.Hands);
    }

    /// <summary>A line that takes nothing off a blow and serves neither his swings nor his rests gets no first place by running out. No pass begins for its price, and it leaves the mana to the line of a blow that he lacks.</summary>
    [Fact]
    public void A_line_that_changes_no_blow_waits_its_turn_when_it_has_run_out()
    {
        var t = Rig(mana: 100, max: 100, [("Regeneration Self", 2)], ground: Bludgeon);
        t.Run(t.Pass());
        var paid = Assert.Single(Casts(t)).Mana;
        t.Tick(1_800); // a line stands 1,800 s
        Learn(t, "Bludgeon Protection Self", 3);
        t.Caster.SetVitals((uint)paid, Stamina(t).Max);

        Assert.False(Due(t));
        Assert.True(t.While(_ => !Due(t), 300));
        t.Run(t.Pass());
        Assert.Equal(["Regeneration Self", "Bludgeon Protection Self"], Casts(t).Select(c => c.Line));
    }

    /// <summary>
    /// The mastery of his weapon is worth the blows of the time that a kill then takes less: over creatures that his strikes seldom land on it goes before a line of a few hundredths, over those they always land on after every line of a
    /// blow, and where nothing is known of them after those too.
    /// </summary>
    [Theory]
    [InlineData(200u, true)]
    [InlineData(1u, false)]
    [InlineData(null, false)]
    public void The_mastery_of_his_weapon_is_weighed_by_the_strikes_it_lands(uint? defence, bool first)
    {
        const string Mastery = "Heavy Weapon Mastery Self";
        var t = Rig(mana: 400, max: 400, [(Mastery, 4), ("Bludgeon Protection Self", 1)], ground: Bludgeon);
        t.View.Actions.Identify(t.Dirk);
        Assert.True(t.While(_ => !t.State.Appraisals.TryGet(t.Dirk, out var _), 60));
        var pass = t.Pass();
        pass.GroundDefences = defence is { } d ? [d] : null;

        t.Run(pass);

        Dump(t);
        Assert.Equal(first ? [Mastery, "Bludgeon Protection Self"] : ["Bludgeon Protection Self", Mastery], Casts(t).Select(c => c.Line));
    }

    /// <summary>The mana pays for the cheapest line and the pool is not full: whoever would begin a pass, nothing is cast and his hands keep what they hold.</summary>
    [Theory]
    [InlineData("pass")]
    [InlineData("station")]
    [InlineData("driver")]
    [InlineData("death")]
    public void With_a_pool_that_is_filling_no_caller_puts_his_weapon_away(string caller)
    {
        var t = Rig(mana: 25, max: 60, [(Impenetrability, 2), (BludgeonBane, 2)]);
        var log = t.R.H.Log;
        switch (caller)
        {
            case "pass":
                var pass = t.Pass();
                Assert.Equal(BuffStatus.Done, t.Run(pass));
                Assert.True(pass.LinesDue);
                break;
            case "station":
                var station = new BuffScenario(GearKit.Bare, t.Caster.Table, t.Options, log, endSession: false, noGrant: true) { EndPass = BuffEndPass.Driver };
                Assert.True(t.While(now => station.Step(t.View, now) == ScenarioStatus.Running, 60));
                Assert.Equal(("done", null), (station.Stage, station.Failure));
                break;
            case "driver":
                var driver = new RebuffDriver(t.Pass(), t.View.Actions, t.View, t.Options, log);
                t.While(now =>
                {
                    driver.Tick(now);
                    return true;
                }, 60);
                Assert.Equal(0, driver.Passes);
                break;
            default:
                using (var leg = new OwnPassLeg(t.Caster.Table, t.Options, log))
                {
                    Assert.True(t.While(now => leg.Step(t.View, now) == ScenarioStatus.Running && leg.Stage != "place", 60));
                    Assert.Null(leg.Failure);
                }

                break;
        }

        Assert.InRange(Mana(t), 25u, 59u);
        Assert.Empty(t.Caster.Answered);
        Assert.Empty(t.Moves);
        Assert.Equal(Armed, t.Hands.Hands);
    }

    /// <summary>
    /// A line is due on himself while a piece he wears would gain by it: not on plate that carries the level or a higher one itself, but on his clothes under it, for a level above the plate's, and on a piece whose own spell is off, because
    /// it has no mana, asks more Arcane Lore than he has, or ran out of mana and was not worn again since it was filled. The shield is asked for itself, and a cantrip on it stands beside a line (spell 4667, of another family).
    /// </summary>
    [Theory]
    [InlineData("plate", "round", 2, "shield")]
    [InlineData("plate", "round", 3, "shield, himself")]
    [InlineData("plate over clothes", "round", 2, "shield, himself")]
    [InlineData("plate without mana", "round", 2, "shield, himself")]
    [InlineData("plate beyond his lore", "round", 2, "shield, himself")]
    [InlineData("plate whose helm ran out", "round", 2, "shield, himself")]
    [InlineData("plate", "superior", 2, "")]
    [InlineData("plate", "superior", 3, "himself")]
    [InlineData("plate", "superior", 5, "himself, shield")]
    [InlineData("plate", "round with a cantrip", 2, "shield")]
    public void A_piece_that_carries_the_line_itself_asks_for_no_cast_of_it(string wears, string shield, int level, string at)
    {
        static IReadOnlyList<HandItem> With(uint property, int value) => [.. Plate.Select(p => p with { Ints = new Dictionary<uint, int>(p.Ints) { [property] = value } })];
        var worn = wears switch
        {
            "plate over clothes" => SwordsmanSheet.Worn,
            "plate without mana" => With(107, 0),
            "plate beyond his lore" => With(109, 400),
            _ => Plate,
        };
        using var marks = CasterSpellsDropped.Isolate();
        if (wears == "plate whose helm ran out")
        {
            Assert.True(new WornManaWatch(new WorldActionRig().H.Log, "test").OnChat("Your Pathwarden Helm is out of Mana.", 0));
        }

        var t = Rig(mana: 200, max: 200, [(Impenetrability, level)], worn, shield switch { "superior" => StrongShield, "round" => null, _ => SwordsmanSheet.Shield with { Spells = [4667] } });
        var hands = t.Hands.Hands;

        t.Run(t.Pass());

        Dump(t);
        Assert.Equal(at, string.Join(", ", Casts(t).Select(c => c.Mana == 10 * level ? "shield" : "himself")));
        Assert.Equal((at.Length == 0 ? 0 : 8, hands), (t.Moves.Count, t.Hands.Hands));
        Assert.False(Due(t));
    }

    /// <summary>Every station tells its pass what the creatures of his ground deal, at home as in the ground.</summary>
    [Fact]
    public void A_station_tells_its_pass_what_the_creatures_of_his_ground_deal()
    {
        var cave = GroundCatalog.Get("tusker-cave");
        Assert.All(new[] { AutopilotScenario.BuffSpec, AutopilotScenario.UpkeepSpec }, spec => Assert.Equal(Bludgeon, JourneyStations.FieldOptions(spec, new BuffOptions(), cave).GroundDamageTypes));
    }

    /// <summary>
    /// What stands on a piece counts as the server counts it. Of one family the strongest counts, an earlier cast or the piece's own spell, and the families add up: a cantrip (2592, Major Impenetrability) counts beside a line. Read before
    /// and after a pass that casts level III, once on him and once on the shield.
    /// </summary>
    [Theory]
    [InlineData(0, 75, new uint[0])]
    [InlineData(50, 75, new uint[] { 1482 })]
    [InlineData(90, 115, new uint[] { 1482, 2592 })]
    [InlineData(100, 100, new uint[] { 1484 })]
    public void Of_a_family_the_strongest_counts_on_a_piece_and_a_cantrip_beside_it(int before, int after, uint[] spells)
    {
        var suit = BlowFactorTests.Suit with { Spells = [.. spells], Ints = StrongShield.Ints };
        var t = Rig(mana: 200, max: 200, [(Impenetrability, 3)], [suit], ground: Bludgeon);
        t.Examine();
        double Kept() => t.Pass().BlowKept(t.Now);

        Assert.Equal(BlowFactorTests.Mod(120 + before) * BlowFactorTests.Mod(20 * 1.2), Kept(), 1e-6);

        t.Run(t.Pass());

        Assert.Equal(BlowFactorTests.Mod(120 + after) * BlowFactorTests.Mod((20 + 75) * 1.2), Kept(), 1e-6);
    }

    /// <summary>
    /// The most useful line first, by what it takes off a blow of the ground's creatures on what he wears (<see cref="BlowFactorTests"/>): the shield's when the shield is weak, his own when it is strong, and none against a damage that no
    /// creature there deals. A line on himself costs 60 mana here, one at the shield 30.
    /// </summary>
    [Theory]
    [InlineData(false, Bludgeon, "Impenetrability 30, Bludgeon Bane 60, Bludgeon Bane 30, Impenetrability 60")] // by the formula 0.103, 0.055, 0.021 and 0.020 of a blow
    [InlineData(true, Bludgeon, "Bludgeon Bane 60, Bludgeon Bane 30, Impenetrability 60")]
    [InlineData(false, Slash, "Impenetrability 30, Blade Bane 60, Blade Bane 30, Impenetrability 60")] // 0.083, 0.041, 0.0184 and 0.0181
    public void The_most_useful_line_goes_first(bool strongShield, uint ground, string expected)
    {
        var t = Rig(mana: 400, max: 400, [(BludgeonBane, 3), (BladeBane, 3), (Impenetrability, 3)], shield: strongShield ? StrongShield : null, ground: ground);

        t.Run(t.Pass());

        Dump(t);
        Assert.Equal(expected, string.Join(", ", Casts(t).Select(c => c.Line + " " + c.Mana)));
    }

    /// <summary>What a line on himself takes off a blow is weighed against the armour lines, and a line that changes no blow comes last.</summary>
    [Fact]
    public void His_body_armour_and_his_protections_are_weighed_with_the_armour_lines()
    {
        var t = Rig(mana: 400, max: 400, [("Regeneration Self", 3), ("Armor Self", 3), (Impenetrability, 3), ("Bludgeon Protection Self", 3), ("Acid Protection Self", 3)], ground: Bludgeon);

        t.Run(t.Pass());

        Dump(t);
        Assert.Equal([Impenetrability, "Bludgeon Protection Self", "Armor Self", Impenetrability, "Regeneration Self"], Casts(t).Select(c => c.Line));
    }

    /// <summary>Lines are left over, and he has stamina, the spells that turn it into mana, and potions: the pass ends with all of his stamina, and nothing is drunk.</summary>
    [Fact]
    public void The_pass_turns_no_stamina_into_mana_and_drinks_nothing()
    {
        var t = Rig(mana: 60, max: 60, [(Impenetrability, 2), (BludgeonBane, 2), (BladeBane, 2), ("Stamina to Mana Self", 5), ("Revitalize Self", 5)]);
        t.Hands.Give(new HandItem("Mana Potion", FighterKit.ManaPotionWcid, 0x80, 0, 150) { Stack = 10 });

        Assert.Equal(BuffStatus.Done, t.Run(t.Pass()));

        Assert.Equal((2, true), (Casts(t).Count, HandsAside.Of(t.State).ManaSpent));
        Assert.Equal(Stamina(t).Max, Stamina(t).Now);
        Assert.DoesNotContain(t.R.H.Net.Sends, s => s.Kind == FakeSendKind.Use);
    }

    /// <summary>The second line fizzles and what is left does not pay for a second try: the pass goes on with a line it does pay for.</summary>
    [Fact]
    public void After_a_fizzle_the_mana_goes_to_a_line_it_still_pays_for()
    {
        var t = Rig(mana: 60, max: 60, [(Impenetrability, 2), (BludgeonBane, 2)]);
        t.Caster.FizzleNext(s => s.Name.StartsWith(BludgeonBane, StringComparison.Ordinal), 1);

        Assert.Equal(BuffStatus.Done, t.Run(t.Pass()));

        Dump(t);
        Assert.Equal([(Impenetrability, 20), (BludgeonBane, 20)], Casts(t)); // 60 less 20, less the fizzle's 5 (Player_Magic.cs 566-572 @95ef426d)
        Assert.Equal(Armed, t.Hands.Hands);
    }

    /// <summary>
    /// His pass fails: the server refuses the wand, or carries out no cast. The autopilot's own station ends well all the same, with his weapon and shield in his hands, and the lines are due again only after the wait of a pass at its limit.
    /// </summary>
    [Theory]
    [InlineData("wand refused")]
    [InlineData("no cast answered")]
    public void A_station_whose_pass_fails_ends_well_and_its_lines_wait(string trouble)
    {
        var t = Rig(mana: 60, max: 60, [(Impenetrability, 2), (BludgeonBane, 2)]);
        if (trouble == "wand refused")
        {
            t.Hands.Refuses.Add(HandItem.TrainingWand.Name);
        }
        else
        {
            t.Caster.TargetedCastHook = (_, _) => true;
        }

        Assert.True(Due(t));
        var station = new BuffScenario(GearKit.Bare, t.Caster.Table, t.Options, t.R.H.Log, endSession: false, noGrant: true) { EndPass = BuffEndPass.Driver };
        Assert.True(t.While(now => station.Step(t.View, now) == ScenarioStatus.Running, 120));

        output.WriteLine($"{trouble}: {station.Stage}, {station.CycleResult?.Failure}");
        Assert.Equal(("done", null), (station.Stage, station.Failure));
        Assert.NotNull(station.CycleResult?.Failure);
        Assert.Equal((Armed, CombatModes.NonCombat), (t.Hands.Hands, t.State.Self.Qualities.CombatMode));
        Assert.Empty(t.Caster.Charged);

        var wait = Lifestone.Client.Session.Grounds.LadderLoader.For(CharacterRole.Fighter).Vitals.BuffPassWaitSeconds;
        Assert.False(Due(t));
        t.Tick(wait - 60);
        Assert.False(Due(t));
        t.Tick(60);
        Assert.True(Due(t));
    }

    /// <summary>
    /// His lines stand with time left and he learns their next level, so they are due for the level alone. The pass for them fails. They wait as lines that do not stand do: his weapon is put away once, and again only when the wait is over.
    /// </summary>
    [Theory]
    [InlineData("the wand stays in the pack")]
    [InlineData("the shield stays on his arm")]
    [InlineData("no cast answered")]
    public void After_a_failed_pass_lines_due_for_a_higher_level_wait_too(string trouble)
    {
        var t = Rig(mana: 110, max: 110, [(Impenetrability, 2), (BludgeonBane, 2)]);
        t.Run(t.Pass());
        t.Tick(600); // the pool is full again, and each line has 1,200 s left
        Assert.False(Due(t));
        Learn(t, Impenetrability, 3);
        Learn(t, BludgeonBane, 3);
        var read = t.Pass();
        var due = read.RebuffDue(t.Now, 300);
        Assert.Equal([Impenetrability + " on the shield", Impenetrability, BludgeonBane + " on the shield", BludgeonBane], due.OrderDescending(StringComparer.Ordinal)); // his plate carries level II of Impenetrability by itself, so level III is due there too
        Assert.Equal(due, read.StrongerNames);
        switch (trouble)
        {
            case "the wand stays in the pack":
                t.Hands.Refuses.Add(HandItem.TrainingWand.Name);
                break;
            case "the shield stays on his arm":
                t.Hands.RefusesPack.Add(SwordsmanSheet.Shield.Name);
                break;
            default:
                (t.Caster.CastHook, t.Caster.TargetedCastHook) = (_ => true, (_, _) => true);
                break;
        }

        var casts = Casts(t).Count;
        Assert.Equal(1, Passes(t, Wait - 10)); // at the end of it the lines still stand past the margin
        Assert.Equal((casts, Armed), (Casts(t).Count, t.Hands.Hands));

        t.Tick(30);
        Assert.True(Due(t));
    }

    /// <summary>
    /// The server answers a cast and enchants nothing: an error code, or a bare end with no piece and no enchantment named. No mana goes, so the pool still pays for the line. It waits all the same, the lines beside it are cast, and once the
    /// wait is over it is cast too.
    /// </summary>
    [Theory]
    [InlineData("the shield", 0x0400u)] // a component is missing by the server's count
    [InlineData("the shield", CastAttempt.BusyCode)]
    [InlineData("the shield", CastAttempt.InTheAirCode)]
    [InlineData("the shield", 0u)]
    [InlineData("himself", 0x0400u)]
    [InlineData("himself", 0u)]
    public void A_line_the_server_answers_without_casting_waits(string at, uint code)
    {
        var t = Rig(mana: 110, max: 110, [(Impenetrability, 2), ("Armor Self", 2)]);
        var (asked, refuses) = (0, true);
        bool Answer(bool his)
        {
            if (!refuses || !his)
            {
                return false;
            }

            asked++;
            t.R.UseDone(code);
            return true;
        }

        t.Caster.TargetedCastHook = (_, guid) => Answer(at == "the shield" && guid == t.Shield);
        t.Caster.CastHook = spell => Answer(at == "himself" && SwordsmanPassRig.LineOf(spell)!.Name == "Armor Self");

        Assert.Equal(1, Passes(t, Wait - 10));

        Dump(t);
        var (missed, cast) = at == "himself" ? ("Armor Self", Impenetrability) : (Impenetrability, "Armor Self");
        if (code != CastAttempt.InTheAirCode) // that one is asked again until CastAttempt.MaxAirSeconds are over
        {
            Assert.Equal(code == CastAttempt.BusyCode ? 1 + CastRules.DefaultBusyRetries : 1, asked); // a busy answer is asked again within the one cast
        }

        Assert.Equal([cast], Casts(t).Select(c => c.Line));
        Assert.Contains(t.R.H.Log.Lines, l => l.Contains("buff: pass: the server answered and cast nothing: not due again for 900 s: " + missed, StringComparison.Ordinal));

        refuses = false;
        Assert.Equal(1, Passes(t, 60));
        Assert.Equal([cast, missed], Casts(t).Select(c => c.Line));
    }

    /// <summary>A fizzle is luck and takes mana, so its line does not wait: it is due again as soon as the mana pays for it.</summary>
    [Fact]
    public void A_line_that_fizzled_is_due_again_while_the_mana_pays()
    {
        var t = Rig(mana: 60, max: 60, [(Impenetrability, 1)]);
        t.Caster.FizzleNext(_ => true, 3); // the first cast and both of its tries again

        t.Run(t.Pass());

        Dump(t);
        Assert.Empty(Casts(t));
        Assert.InRange(Mana(t), 45u, 50u); // 5 mana a fizzle (Player_Magic.cs 566-572 @95ef426d), and what came back meanwhile
        Assert.True(Due(t));
    }

    /// <summary>
    /// The server names his pieces but one. The mana went, so the line does not wait: it is cast again once the mana pays for it, and that second cast tells that the piece cannot be enchanted (<see cref="BuffCycle.SilentCastsToLearn"/>).
    /// </summary>
    [Fact]
    public void A_line_that_missed_one_of_his_pieces_does_not_wait()
    {
        var t = Rig(mana: 110, max: 110, [(Impenetrability, 3)]); // his plate has level II of its own
        t.Examine();
        t.Caster.SilencePiece(Plate[0].Name);

        var passes = Passes(t, Wait - 10);

        Dump(t);
        Assert.Equal(BuffCycle.SilentCastsToLearn, passes);
        Assert.Equal((1, 1 + BuffCycle.SilentCastsToLearn), (t.ShieldLines.Count, t.CastLines.Count));
        Assert.False(Due(t));
    }

    /// <summary>
    /// He has no wand, or no room in his packs for his weapon and shield, and a pass is begun all the same, as at a login whose worn pieces are not examined yet. It ends by the name of what is missing and holds no line back: they are due
    /// as soon as he has it.
    /// </summary>
    [Theory]
    [InlineData("wand", "swap:caster-missing", false)]
    [InlineData("wand", "swap:caster-missing", true)]
    [InlineData("room", "swap:no-room", false)]
    [InlineData("room", "swap:no-room", true)]
    public void What_his_hands_lack_holds_no_line_back(string lack, string failure, bool station)
    {
        var t = new SwordsmanPassRig(held: false) { Options = new BuffOptions { DriverUnattended = true } };
        t.Hands.Wear(HandItem.AcademyDirk);
        t.Hands.Wear(SwordsmanSheet.Shield);
        var fill = new List<uint>();
        if (lack == "room")
        {
            t.Hands.Give(HandItem.TrainingWand);
            while (Lifestone.Client.Session.Quartermaster.PackView.ReceiveRoom(t.State) > 1)
            {
                fill.Add(t.Hands.Give(HandItem.TrainingDirk));
            }
        }

        t.Hands.Ops.Clear();
        BuffResult? ended;
        if (station)
        {
            var run = new BuffScenario(GearKit.Bare, t.Caster.Table, t.Options, t.R.H.Log, endSession: false, noGrant: true) { EndPass = BuffEndPass.Driver };
            Assert.True(t.While(now => run.Step(t.View, now) == ScenarioStatus.Running, 60));
            ended = run.CycleResult;
        }
        else
        {
            var pass = t.Pass();
            t.Run(pass);
            ended = pass.Result;
        }

        Assert.StartsWith(failure, ended!.Failure, StringComparison.Ordinal);
        Assert.Empty(t.Moves);
        Assert.False(Due(t));

        if (lack == "wand")
        {
            t.Hands.Give(HandItem.TrainingWand);
        }
        else
        {
            t.R.H.R.Reducer.OnInventoryRemoveObject(t.R.H.R.Context, new InventoryRemoveObjectMsg(fill[0])); // one more free slot, as a sale leaves it
        }

        t.Tick();
        Assert.True(Due(t));
    }

    /// <summary>
    /// The panel's words for hands that come back with nothing cast are for a pass that could cast nothing: the wand did not come, or the server answered every cast with nothing. They are not for one that cast one line of two, nor for one
    /// an attacker ended, and the next pass that casts clears them.
    /// </summary>
    [Theory]
    [InlineData("the wand stays in the pack", true)]
    [InlineData("no cast lands", true)]
    [InlineData("one of two casts lands", false)]
    [InlineData("something attacks him", false)]
    public void Only_a_pass_that_could_cast_nothing_tells_of_it(string trouble, bool uncast)
    {
        var t = Rig(mana: 110, max: 110, [(Impenetrability, 2), ("Armor Self", 2)]);
        var (answerAt, casts) = (double.PositiveInfinity, 0);
        bool Refused(uint target)
        {
            if (trouble == "one of two casts lands" && target != t.Shield)
            {
                return false;
            }

            casts++;
            if (trouble == "something attacks him")
            {
                t.R.Server((p, s) => AceM3Writers.EvasionDefenderNotification(p, s, "Drudge Slinker"));
            }

            answerAt = t.Now + 1; // the attacker is seen while the cast is under way
            return true;
        }

        if (trouble == "the wand stays in the pack")
        {
            t.Hands.Refuses.Add(HandItem.TrainingWand.Name);
        }
        else
        {
            t.Caster.TargetedCastHook = (_, target) => Refused(target);
        }

        t.Run(t.Pass(), each: () =>
        {
            if (t.Now >= answerAt)
            {
                answerAt = double.PositiveInfinity;
                t.R.UseDone(0x0400);
            }
        });

        Dump(t);
        Assert.Equal((uncast, Armed), (HandsAside.Of(t.State).Uncast, t.Hands.Hands));
        Assert.Equal(trouble switch { "the wand stays in the pack" => 0, "no cast lands" => 2, _ => 1 }, casts);

        t.Hands.Refuses.Clear();
        t.Caster.TargetedCastHook = null;
        t.Tick(Wait);
        t.Run(t.Pass());
        Assert.Equal(["Armor Self", Impenetrability], Casts(t).Select(c => c.Line).Order(StringComparer.Ordinal));
        Assert.False(HandsAside.Of(t.State).Uncast);
    }

    /// <summary>The words are the last pass's alone: one that is turned round while his hands still change is not told as the pass before it, which could cast nothing.</summary>
    [Fact]
    public void A_pass_turned_round_before_its_first_cast_is_not_told_as_the_failed_one_before_it()
    {
        var t = Rig(mana: 110, max: 110, [(Impenetrability, 2)]);
        t.Hands.Refuses.Add(HandItem.TrainingWand.Name);
        t.Run(t.Pass());
        Assert.True(HandsAside.Of(t.State).Uncast);

        t.Hands.Refuses.Clear();
        t.Tick(Wait);
        var (told, attacked) = (new List<bool>(), false);
        t.Run(t.Pass(), each: () =>
        {
            var aside = HandsAside.Of(t.State);
            if (aside.Move == HandsMove.PuttingAway && !attacked)
            {
                attacked = true;
                t.R.Server((p, s) => AceM3Writers.EvasionDefenderNotification(p, s, "Drudge Slinker"));
            }

            if (aside.Move == HandsMove.TakingBack)
            {
                told.Add(aside.Uncast);
            }
        });

        Dump(t);
        Assert.Empty(Casts(t));
        Assert.NotEmpty(told);
        Assert.DoesNotContain(true, told);
        Assert.Equal(Armed, t.Hands.Hands);
    }

    /// <summary>Why a line is not due is in the log once for as long as the reason stands, and again when it is another: the autopilot reads its lines through one cycle for the whole run.</summary>
    [Fact]
    public void Why_a_line_is_not_due_is_logged_again_when_the_reason_changes()
    {
        var t = Rig(mana: 60, max: 60, [(BludgeonBane, 2)]);
        t.Examine();
        var read = t.Pass();
        var told = new List<string>();
        foreach (var ground in new[] { Slash, Slash, 0x2u, Bludgeon, Slash })
        {
            var before = t.R.H.Log.Lines.Count;
            read.GroundDamageTypes = ground;
            Assert.Equal(ground == Bludgeon, read.RebuffDue(t.Now, 300).Count > 0);
            told.Add(string.Join(", ", t.R.H.Log.Lines.Skip(before).Where(l => l.EndsWith(": not due", StringComparison.Ordinal) && l.Contains("pass: " + BludgeonBane + ":", StringComparison.Ordinal)).Select(l => l[(l.IndexOf("0x", StringComparison.Ordinal) + 2)..^9])));
        }

        Assert.Equal(["1", "", "2", "", "1"], told);
    }

    private static double Wait => LadderLoader.For(CharacterRole.Fighter).Vitals.BuffPassWaitSeconds;

    /// <summary>How often his fight would stop for a pass within <paramref name="seconds"/>, with a look every 5 s as the upkeep makes it.</summary>
    private static int Passes(SwordsmanPassRig t, double seconds)
    {
        var passes = 0;
        for (var end = t.Now + seconds; t.Now < end; t.Tick(5))
        {
            if (Due(t))
            {
                t.Run(t.Pass());
                passes++;
            }
        }

        return passes;
    }

    private static void Learn(SwordsmanPassRig t, string line, int level) => t.State.Self.Spellbook.Learn(CharacterRole.Fighter.Buffs.LineNamed(line)!.Spells[level - 1].Id);

    private void Dump(SwordsmanPassRig t)
    {
        foreach (var line in t.R.H.Log.Lines.Where(l => l.Contains("buff: pass:", StringComparison.Ordinal)))
        {
            output.WriteLine(line);
        }
    }
}
