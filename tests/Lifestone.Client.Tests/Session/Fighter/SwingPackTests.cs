using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Actions;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Dat;
using Lifestone.Data.Magic;
using Lifestone.Data.Tests;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Fighter;

/// <summary>
/// How many of a kind the group rule (<see cref="PullOnPurpose"/>) lets him take on at once, against what the simulator has such a pack do to him with no heal: <c>tools/fight-sim.ps1 packs</c> for him at the level with the
/// bot's round, as <see cref="SwingRig.IsWhole"/> builds him. Every figure of the race is the vitals guard's own read of the live state: his kill, what a creature's blows take of his health and his stamina, what comes back
/// (docs/hazzard.md, "How a hunt goes").
/// </summary>
public sealed class SwingPackTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private const uint First = 0x80001000, Pack = 0x80002000;

    /// <summary>He in the live state of the rig, and the guard that reads it.</summary>
    private (SwingRig Rig, IGameSessionView View, AutopilotVitalsGuard Guard) Him(int level, bool staminaRanks, uint? stamina = null, (int LifeMagic, int Healing, uint Mana, uint[] Spells)? magic = null, int? load = null, ILogSink? log = null)
    {
        var rig = new SwingRig(fixture.Dats) { Load = load };
        rig.Magic = magic ?? rig.Magic;
        rig.IsWhole(level, stamina, staminaRanks);
        var view = new View(rig, fixture.Dats);
        var ground = GroundCatalog.Get("holtburg-redoubt");
        return (rig, view, new AutopilotVitalsGuard(magic is null ? new Dictionary<uint, SpellInfo>() : SpellTableData.Load(fixture.Dats).Spells, ground, new AutopilotOptions(), 0.9, new HostileWatch(view, ground, 20), log ?? NullLogSink.Instance)
        {
            SwingSide = new SwingSide(fixture.Dats, NullLogSink.Instance),
            Times = CreatureAttackTimes.For(fixture.Dats),
        });
    }

    [RequiresDatsTheory] // level, creature; how many the rule lets him take on, of fourteen
    [InlineData(12, 11, 10)] // he dies in 0.4 % of such packs, in 19.9 % of 11
    [InlineData(12, 1627, 6)] // 0.5 %, 4.6 % of 7
    [InlineData(12, 235, 4)] // 1.0 %, 17.1 % of 5
    [InlineData(35, 24306, 4)] // 0.0 %, 0.7 % of 5
    [InlineData(35, 1629, 9)] // 0.0 %, 3.4 % of 10
    [InlineData(35, 11540, 2)] // 0.0 %, 1.8 % of 3
    [InlineData(35, 22520, 12)] // 0.0 %, 0.0 % of 13, 8.4 % of 14
    public void The_group_rule_takes_on_no_more_than_the_simulator_has_him_live_through(int level, uint wcid, int count) => TakesOn(level, wcid, count, staminaRanks: true, offered: 14);

    /// <summary>The same, of ten, before his ranks in Max Stamina: a smaller bar carries him through fewer.</summary>
    [RequiresDatsTheory]
    [InlineData(12, 11, 9)] // he dies in 0.0 % of such packs, in 4.3 % of 10
    [InlineData(12, 1627, 6)] // 0.8 %, 8.4 % of 7
    [InlineData(12, 235, 4)] // 0.7 %, 14.1 % of 5
    [InlineData(35, 24306, 4)] // 0.0 %, 9.6 % of 5
    [InlineData(35, 1629, 8)] // 0.0 %, 6.9 % of 9; his stamina ends before the last falls
    [InlineData(35, 11540, 2)] // 0.0 %, 47.4 % of 3, whose kills take more stamina than he has
    [InlineData(35, 22520, 10)] // 0.0 %
    public void The_group_rule_takes_on_as_many_as_the_simulator_has_him_live_through(int level, uint wcid, int count) => TakesOn(level, wcid, count, staminaRanks: false);

    /// <summary>Half his health given for stamina is gone for what he takes on, as after a hit, whether or not the move that gives it back still runs. A cast on its way is the race's own to count, so what it took already stays in.</summary>
    [RequiresDatsTheory]
    [InlineData(12, 1627, "hit", 4)]
    [InlineData(12, 1627, "given", 4)]
    [InlineData(12, 1627, "given, and the move is over", 4)]
    [InlineData(12, 1627, "a cast is on its way", 6)]
    [InlineData(35, 24306, "hit", 2)]
    [InlineData(35, 24306, "given", 2)]
    [InlineData(35, 24306, "given, and the move is over", 2)]
    [InlineData(35, 24306, "a cast is on its way", 4)]
    public void What_he_gave_of_his_health_is_gone_for_the_group_rule(int level, uint wcid, string how, int count) => TakesOn(level, wcid, count, staminaRanks: true, before: rig =>
    {
        Assert.True(rig.State.Self.Qualities.TryGetVitalLevels(FighterTemplate.MaxHealth, out var health, out _));
        var (own, takes) = (OwnHealthSpent.Of(rig.State), health / 2);
        if (how != "hit")
        {
            own.Begins(health, takes, 0);
        }

        rig.HealthIs(health - takes);
        if (how.StartsWith("given", StringComparison.Ordinal))
        {
            own.Ends(takes, health - takes);
        }

        if (how.EndsWith("over", StringComparison.Ordinal))
        {
            own.Over();
        }
    });

    /// <summary>The same with a quarter more on him than he can carry: the packs were fought with the Melee Defense that leaves him (<c>--set "Melee Defense=141"</c> at level 12, 221 at 35).</summary>
    [RequiresDatsTheory] // level, creature, his load in percent; how many, of fourteen
    [InlineData(12, 1627, 100, 6)]
    [InlineData(12, 1627, 125, 3)] // he dies in 0.0 % of such packs, in 3.3 % of 4
    [InlineData(12, 235, 100, 4)]
    [InlineData(12, 235, 125, 2)] // 0.0 %, 2.1 % of 3
    [InlineData(35, 1629, 100, 9)]
    [InlineData(35, 1629, 125, 5)] // 0.0 %, 0.9 % of 6
    public void Overloaded_he_takes_on_fewer(int level, uint wcid, int load, int count) => TakesOn(level, wcid, count, staminaRanks: true, offered: 14, load: load);

    /// <summary>A kit counts for the uses left in it, and each use for the swings it costs him.</summary>
    [RequiresDatsTheory] // level, creature, his health in percent, the uses left; how many, of fourteen
    [InlineData(12, 235, 100, 0, 4)]
    [InlineData(12, 235, 100, 1, 5)]
    [InlineData(12, 235, 100, 30, 5)]
    [InlineData(12, 1627, 60, 0, 4)]
    [InlineData(12, 1627, 60, 1, 6)]
    [InlineData(12, 1627, 60, 30, 7)]
    [InlineData(35, 1629, 40, 0, 6)]
    [InlineData(35, 1629, 40, 1, 9)]
    [InlineData(35, 1629, 40, 30, 9)]
    public void The_uses_left_in_his_kits_bound_how_many_he_takes_on(int level, uint wcid, int health, int uses, int count) => TakesOn(level, wcid, count, staminaRanks: true, offered: 14, uses: uses, health: health);

    /// <summary>In the fight, at 30 % of his health with so many Goldenbacks on him: what his kit still gives has to last to the last of them, or he is as one who holds none.</summary>
    [RequiresDatsTheory] // the uses left, how many are on him, whether he lives through it
    [InlineData(0, 2, true)]
    [InlineData(0, 3, false)]
    [InlineData(1, 4, true)]
    [InlineData(1, 5, false)]
    [InlineData(1, 6, false)]
    [InlineData(30, 6, true)]
    public void In_the_fight_a_kit_holds_him_for_the_uses_left_in_it(int uses, int attackers, bool lives)
    {
        var (rig, view, guard) = Him(12, staminaRanks: true);
        rig.HoldsKit(Pack, uses);
        rig.Meets(First, 235, "Goldenback Tusker", 5);
        var one = guard.Coming(view, 0, First, 5, heard: false, "it stands there")!.Value;
        Assert.True(guard.Race(view, 0, out var race, out _));
        race = race with { Health = 18 };
        for (var i = 0; i < attackers; i++)
        {
            race = AsTheyCome.With(in race, one.Name, one.IncomingPerSecond!.Value, one.LargestHit, one.Health!.Value, one.KillSeconds!.Value, one.Stamina);
        }

        var answer = LosingRace.Decide(in race);

        output.WriteLine(LosingRace.Words(in race, in answer));
        Assert.Equal((lives, !lives), (answer.LivesThrough, answer.NoWayOut));
        Assert.Equal(uses > 0, LosingRace.Words(in race, in answer).Contains($"; {uses} use(s) to heal with, of 23.6 health in 2.3 s", StringComparison.Ordinal));
    }

    private void TakesOn(int level, uint wcid, int count, bool staminaRanks, uint offered = 10, Action<SwingRig>? before = null, int? load = null, int uses = 0, int? health = null)
    {
        var (rig, view, guard) = Him(level, staminaRanks, load: load);
        rig.HoldsKit(Pack, uses);
        before?.Invoke(rig);
        var name = Bestiary.Find(wcid)!.Identity.Name;
        var pack = new List<ComingCreature>();
        for (var i = 0u; i < offered; i++)
        {
            rig.Meets(First + i, wcid, name, 5);
            pack.Add(guard.Coming(view, 0, First + i, 5, heard: false, "it stands there")!.Value);
        }

        Assert.True(guard.Race(view, 0, out var race, out _));
        Assert.True(view.State.Self.Qualities.TryGetVitalLevels(FighterTemplate.MaxHealth, out _, out var most));

        var rule = PullOnPurpose.Decide(health is { } percent ? race with { Health = (uint)(most * percent / 100) } : race, pack, most);

        output.WriteLine($"level {level}, {name}: {pack[0].Why}; {pack[0].Stamina}; {rule.Why}");
        Assert.Equal(count, rule.Fits);
    }

    /// <summary>
    /// What one of a kind does to him: the damage a second as he fights, the same in peace mode, there with no stamina left, and its largest hit there. Beside each row what ACE's own code gives for the same sheet
    /// (tools/fight-sim.ps1 matchup, as it is and with --peace).
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(12, 11, 0.05, 0.19, 0.73, 6)] // 0.06, 0.19, 0.74, 6
    [InlineData(12, 1627, 0.22, 0.64, 1.37, 10)] // 0.22, 0.64, 1.38, 10
    [InlineData(35, 22520, 0.01, 0.24, 1.96, 13)] // 0.01, 0.25, 1.94, 13
    [InlineData(35, 24306, 0.58, 3.21, 3.67, 15)] // 0.46, 2.74, 3.12, 15: a hit is priced at his least covered part
    [InlineData(35, 205, 0.12, 0.40, 1.15, 12)] // 0.09, 0.36, 1.05, 12: it throws what it holds
    public void Peace_mode_costs_him_what_the_simulator_has_it_cost(int level, uint wcid, double fights, double stands, double atNone, double largest)
    {
        var (rig, view, guard) = Him(level, staminaRanks: true);
        rig.Meets(First, wcid, Bestiary.Find(wcid)!.Identity.Name, 5);
        var one = guard.Coming(view, 0, First, 5, heard: false, "it stands there")!.Value;
        var peace = one.Stamina.InPeace;
        Assert.Equal((fights, stands, atNone, largest), (Math.Round(one.IncomingPerSecond!.Value, 2), Math.Round(peace.PerSecond, 2), Math.Round(peace.AtNone, 2), Math.Round(peace.LargestHit)));
    }

    /// <summary>The race of a hunt, of a walk's guard and of the group before a pull is one read, and the stamina drinks of his pack are in it.</summary>
    [RequiresDatsFact]
    public void The_stamina_drinks_of_his_pack_are_in_the_race()
    {
        var (rig, view, guard) = Him(35, staminaRanks: true);
        Assert.True(guard.Race(view, 0, out var without, out _));
        rig.HoldsStaminaDrinks(0x80000C11, 8, 25);
        Assert.True(guard.Race(view, 0, out var with, out _));

        Assert.Equal(default, without.Stamina!.Value.Drinks);
        Assert.Equal(new StaminaDrinks(8, 25, RemedyTimes.Drink(rig.State.Self.Qualities.CombatMode).Whole), with.Stamina!.Value.Drinks);
        Assert.Equal(without.Stamina.Value.Now, with.Stamina.Value.Now);
    }

    /// <summary>
    /// A long fight takes drink after drink, and in the seconds of each he only loses health. He heals it back: the race of the fight he is in counts that, and so does the way home's. The group rule, which can still leave a creature
    /// alone, is asked on the same figures and does not.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(11540, 3, 30, true, true)]
    [InlineData(11540, 3, 40, true, false)]
    [InlineData(11540, 3, 50, true, false)]
    [InlineData(22520, 14, 50, true, false)]
    [InlineData(11540, 4, 50, false, false)] // his drinks are gone before the last of them falls
    public void What_his_drinks_cost_him_is_healed_back_in_the_fight_he_is_in(uint wcid, int count, uint hit, bool inIt, bool before)
    {
        var (rig, view, guard) = Him(35, staminaRanks: true, stamina: 45);
        rig.HoldsKit(Pack, 200);
        rig.HoldsStaminaDrinks(0x80000C11, 18, 25);
        var name = Bestiary.Find(wcid)!.Identity.Name;
        for (var i = 0u; i < count; i++)
        {
            rig.Meets(First + i, wcid, name, 2);
        }

        rig.Struck(name, hit);
        Assert.True(guard.Race(view, view.Clock.Now, out var race, out var answer));
        Assert.True(guard.RaceWithRunners(view, view.Clock.Now, out _, out var home));
        var apart = LosingRace.Decide(in race);

        Assert.True((inIt, inIt, before) == (answer.LivesToTheEnd, home.LivesToTheEnd, apart.LivesToTheEnd), LosingRace.Words(in race, in answer));
    }

    /// <summary>
    /// With an empty bar and a kit, which heals nothing then. The spell is in the race where he falls without it. The guard calls for it where it lets him live to the last kill, and where he falls either way and can not get home. Where he
    /// can, he leaves without it.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(12, false, 236, 1, 72u, "he lives with it")]
    [InlineData(12, false, 236, 1, 9u, "his mana pays for none")] // a cast takes 10
    [InlineData(12, false, 11, 1, 72u, "nearer to the kill")]
    [InlineData(12, false, 211, 2, 72u, "he leaves")]
    [InlineData(35, false, 205, 2, 72u, "he lives with it")]
    [InlineData(35, false, 22520, 1, 72u, "nearer to the kill")]
    [InlineData(35, false, 4259, 3, 72u, "he leaves")]
    [InlineData(35, true, 22520, 1, 72u, "he lives without it")]
    [InlineData(35, true, 22520, 5, 72u, "he lives without it")]
    public void The_spell_is_in_the_race_where_he_falls_without_it(int level, bool round, uint wcid, int count, uint mana, string how)
    {
        var (rig, view, guard) = Him(level, staminaRanks: true, stamina: 0, magic: (level == 12 ? 80 : 160, level == 12 ? 104 : 200, mana, level == 12 ? [1272] : [1272, 1273, 1274]));
        if (!round)
        {
            var (strength, coordination, quickness, endurance, heavy) = level == 12 ? (121, 119, 28, 31, 148) : (185, 183, 90, 95, 255);
            rig.Is(strength, coordination, quickness, endurance, heavy, []);
        }

        rig.HoldsAWand(First - 1);
        rig.HoldsKit(First - 2, 20);
        for (var i = 0u; i < count; i++)
        {
            rig.Meets(First + i, wcid, "Creature", 1);
        }

        rig.Struck("Creature", 1);
        Assert.True(guard.Race(view, view.Clock.Now, out var race, out var answer));
        var said = answer switch
        {
            { StaminaCasts: 0, LivesToTheEnd: true } => "he lives without it",
            { StaminaCasts: 0 } => "his mana pays for none",
            { LivesToTheEnd: true, Lost: false } => "he lives with it",
            { NoWayOut: true, Lost: false } => "nearer to the kill",
            { Lost: true } => "he leaves",
            _ => "TODO",
        };
        Assert.True(how == said, $"{said}: {LosingRace.Words(in race, in answer)}");
        Assert.Equal(mana >= 10, race.Stamina!.Value is { Spell: { Count: > 0, Seconds: > 0 }, Heals: { Uses: > 0, Gift: > 0 } });
        Assert.Equal(how is "he lives with it" or "nearer to the kill", SecondWind.Of(rig.State).Called(view.Clock.Now));
    }

    /// <summary>
    /// The server names an attacker by its kind alone, so for some seconds after one struck him the live race counts all of the kind that stand in reach, and the rule adds none of them a second time. The fight knows which one it was: once that
    /// one is dead and no attack has come since, nobody is on him, what it took goes on no longer, and the six are weighed as a pull.
    /// </summary>
    [RequiresDatsFact]
    public void Once_the_one_that_struck_him_is_dead_the_others_of_its_kind_are_not_on_him()
    {
        const uint crimsonback = 1627;
        var (rig, view, guard) = Him(12, staminaRanks: true);
        var name = Bestiary.Find(crimsonback)!.Identity.Name;
        var pull = new List<WakeCreature>();
        for (var i = 0u; i < 6; i++)
        {
            rig.Meets(First + i, crimsonback, name, 5);
            var it = view.State.Objects.All.Single(o => o.Guid == First + i);
            pull.Add(HostileCreatureFeed.WakeAt(it, it.Position!.Value, null, onHer: false));
        }

        var dead = false;
        guard.NobodyOnHim = (_, _) => dead;

        (int OnHim, bool Over, int Added, PullCall Call) Read()
        {
            Assert.True(guard.Race(view, view.Clock.Now, out var race, out _));
            var rule = guard.Pull(view, view.Clock.Now, pull)!;
            output.WriteLine($"{view.Clock.Now:0}: {race.Attackers} on him, {rule.Why}");
            return (race.Attackers, race.LossIsOver, rule.Count, rule.Call);
        }

        Assert.Equal((0, false, 6, PullCall.Pull), Read());
        rig.Struck(name, 9);
        Assert.Equal((6, false, 0), (Read().OnHim, Read().Over, Read().Added));

        rig.Kills(name);
        dead = true;
        Assert.Equal((0, true, 6, PullCall.Pull), Read());

        rig.Passes(1);
        rig.Struck(name, 9); // by one that the fight has not named yet
        Assert.Equal((6, false, 0), (Read().OnHim, Read().Over, Read().Added));
    }

    /// <summary>A kind that has attacked him for the whole of the hits' window counts as the ones that strike, and never as all of it that sleep within reach.</summary>
    [RequiresDatsFact]
    public void Those_that_sleep_in_reach_are_not_on_him_however_long_the_fight()
    {
        const uint crimsonback = 1627;
        var (rig, view, guard) = Him(35, staminaRanks: true);
        var name = Bestiary.Find(crimsonback)!.Identity.Name;
        rig.Meets(First, crimsonback, name, 2);
        for (var i = 1u; i < 17; i++)
        {
            rig.Meets(First + i, crimsonback, name, 20);
        }

        for (var attack = 0; attack < 7; attack++)
        {
            rig.Passes(2.5);
            rig.Struck(name, 3);
            guard.Sample(view, view.Clock.Now);
        }

        Assert.True(guard.Race(view, view.Clock.Now, out var race, out _));
        output.WriteLine($"{race.Attackers} on him: {race.IncomingWhy}");

        Assert.InRange(race.Attackers, 1, 2); // by his attacks heard: one makes seven in fifteen seconds only if it strikes every 2.5 s
    }

    /// <summary>
    /// A way home that binds his hands is weighed on those that run at him too, each as if it were on him already. One that runs at another and one that stands are not counted, and one that struck him is not counted twice.
    /// </summary>
    [RequiresDatsFact]
    public void Those_that_run_at_him_count_before_they_strike()
    {
        const uint crimsonback = 1627;
        var (rig, view, guard) = Him(12, staminaRanks: true);
        var name = Bestiary.Find(crimsonback)!.Identity.Name;
        (int OnHim, int Coming, bool LivesThrough, double Takes) Read()
        {
            Assert.True(guard.Race(view, view.Clock.Now, out var race, out _));
            Assert.True(guard.RaceWithRunners(view, view.Clock.Now, out var all, out var answer));
            output.WriteLine($"{race.Attackers} on him, {all.Attackers} with the runners ({all.IncomingWhy}): the motion takes {answer.WayOutTakes:0.0} of {all.Health}");
            return (race.Attackers, all.Attackers, answer.LivesThrough, Math.Round(answer.WayOutTakes));
        }

        for (var i = 0u; i < 4; i++)
        {
            rig.Meets(First + i, crimsonback, name, 12 + i);
        }

        rig.RunsAt(First + 3, who: 0x50000999);
        Assert.Equal(0, Read().Coming);
        rig.RunsAt(First);
        var one = Read();
        rig.RunsAt(First + 1);
        var two = Read();
        Assert.Equal((0, 1, true, 0, 2, true), (one.OnHim, one.Coming, one.LivesThrough, two.OnHim, two.Coming, two.LivesThrough));

        rig.Struck(name, 4); // the server names the kind alone: the race takes the nearest for the one that struck, and only the other runner is added to it
        var struck = Read();
        Assert.Equal((1, 2), (struck.OnHim, struck.Coming));
    }

    /// <summary>The server has not said what he carries: his defences are read whole, and the guard says so once by name.</summary>
    [RequiresDatsTheory]
    [InlineData(null, 1)]
    [InlineData(80, 0)]
    public void A_load_that_is_not_read_is_said_once(int? load, int lines)
    {
        var log = new RecordingLogSink();
        var (_, view, guard) = Him(12, staminaRanks: true, load: load, log: log);

        Assert.True(guard.Race(view, 0, out _, out _));
        Assert.True(guard.Race(view, 1, out _, out _));

        Assert.Equal(lines, log.Lines.Count(l => l.Contains("TODO(defence-load-unread)", StringComparison.Ordinal)));
    }

    /// <summary>In his own pass of buffs he holds a wand on purpose: the guard's question for his swing is answered in plain words, once, and no figure of it is missing.</summary>
    [RequiresDatsFact]
    public void A_wand_in_his_hands_is_no_unknown()
    {
        var rig = new SwingRig(fixture.Dats);
        rig.IsWhole(12);
        var log = new RecordingLogSink();
        var side = new SwingSide(fixture.Dats, log);
        var view = new View(rig, fixture.Dats);
        const uint Wand = 0x80002000;
        rig.Leaves(SwingRig.Sword);
        rig.Leaves(SwingRig.Shield);
        rig.Has(Wand, "Training Wand", 50);
        rig.Wields(Wand, EquipMask.Held);

        Assert.All(new[] { side.At(view, 1627, 0), side.At(view, 0, 2) }, answer => Assert.Null(answer.Choice));
        Assert.Contains("Training Wand", Assert.Single(log.Lines), StringComparison.Ordinal);
        Assert.DoesNotContain("TODO", log.Lines[0], StringComparison.Ordinal);

        rig.Leaves(Wand);
        rig.Wields(SwingRig.Sword, EquipMask.MeleeWeapon);
        Assert.NotNull(side.At(view, 1627, 4).Choice);
    }

    /// <summary>The last half minute holds a blow or two, whose luck is not his pace: what a kill takes is worked out from the creature's own data, whatever they gave.</summary>
    [RequiresDatsTheory]
    [InlineData(1)]
    [InlineData(300)]
    public void The_luck_of_his_last_blows_does_not_change_what_a_kill_takes(uint damage)
    {
        var (rig, view, guard) = Him(35, staminaRanks: true);
        var name = Bestiary.Find(1629)!.Identity.Name;
        rig.Meets(First, 1629, name, 5);
        _ = BlowLog.Of(view);
        guard.Sample(view, view.Clock.Now);
        double Kill() => guard.Coming(view, view.Clock.Now, First, 5, heard: false, "it stands there")!.Value.KillSeconds!.Value;
        var before = Kill();
        for (var blow = 0; blow < 3; blow++)
        {
            rig.Passes(2.5);
            rig.Lands(name, damage);
            guard.Sample(view, view.Clock.Now);
        }

        Assert.InRange(before, 1, 60);
        Assert.Equal(before, Kill(), before / 10); // that three of three landed is read; what they gave is not
    }

    private sealed class View(SwingRig rig, DatSet dats) : IGameSessionView
    {
        public GameState State => rig.State;

        public IEventBus Events => rig.Events;

        public IActionApi Actions { get; } = new PortalSpace.FakeActions();

        public PlayerTools Tools => throw new NotSupportedException();

        public SessionClock Clock => rig.Clock;

        public ActionLog ActionLog { get; } = new();

        public Lifestone.Net.Diagnostics.LinkStats Link => default;

        public DatSet? Dats => dats;

        public SkillTableData? SkillTable { get; } = SkillTableData.Load(dats);
    }
}
