using System.Globalization;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Data.Magic;
using Lifestone.Data.Tests;
using Lifestone.Tests.Shared.Net;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>The swordsman's own buff pass (docs/hazzard.md, "His own buffs"): his hands empty themselves for it and are filled again, and each armour line lands on what he wears and on the shield in his pack.</summary>
public sealed class SwordsmanOwnBuffsTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private static readonly string[] In = ["pack:Round Shield", "pack:Academy Dirk", "wield:Training Wand", "mode:8"];
    private static readonly string[] Out = ["mode:1", "pack:Training Wand", "wield:Academy Dirk", "wield:Round Shield"];

    private static IEnumerable<string> ArmourLines => CharacterRole.Fighter.Buffs.Lines.Where(l => l.Role == ProfileRole.ItemBuffArmor).Select(l => l.Name);

    [Fact]
    public void A_whole_pass_swaps_once_casts_every_line_and_each_armour_line_at_the_shield_too()
    {
        var t = new SwordsmanPassRig();
        var pass = t.Pass();

        var status = t.Run(pass);

        output.WriteLine($"{pass.Result!.Fields} in {t.Now:0} s: {string.Join(", ", t.Moves)}");
        output.WriteLine(string.Join(", ", t.CastLines));
        Assert.Equal((BuffStatus.Done, null), (status, pass.Result.Failure));
        Assert.Equal([.. In, .. Out], t.Moves);
        Assert.Equal(ArmourLines.Order(), t.ShieldLines.Order());
        Assert.Equal("Academy Dirk + Round Shield", t.Hands.Hands);
        Assert.Equal(CombatModes.NonCombat, t.State.Self.Qualities.CombatMode);
        Assert.Empty(pass.RebuffDue(t.Now, 300));
    }

    [Fact]
    public void A_second_pass_finds_nothing_due_and_moves_nothing()
    {
        var t = new SwordsmanPassRig();
        t.Run(t.Pass());
        var (moves, casts) = (t.Moves.Count, t.Caster.Answered.Count);

        var again = t.Pass();
        t.Run(again);

        Assert.Equal((moves, casts), (t.Moves.Count, t.Caster.Answered.Count));
        Assert.Equal(0, again.Result!.Cast);
    }

    /// <summary>A line at the shield ends its duration after its own cast, though the shield went from the pack to the arm since: it is not due a second before, it is due a second after, and the next pass casts it again once.</summary>
    [Fact]
    public void The_shields_lines_run_out_on_their_own_time_and_each_is_cast_again_once()
    {
        var t = new SwordsmanPassRig();
        var pass = t.Pass();
        const double Margin = 0.5; // a line whose time is over has 0 s left, and due is under the margin
        t.Caster.CastSeconds = 1; // the first line at the shield and the last end seconds apart
        var ends = new List<(string Line, double At)>();
        t.Run(pass, each: () =>
        {
            foreach (var (spell, _) in t.Caster.OnItems.Skip(ends.Count).ToList())
            {
                ends.Add((SwordsmanPassRig.LineOf(spell)!.Name + " on the shield", t.Now + t.Caster.Table[spell].Duration));
            }
        });

        Assert.Equal(ArmourLines.Count(), ends.Count);
        foreach (var (line, at) in new[] { ends[0], ends[^1] })
        {
            t.Tick(at - 1 - t.Now);
            Assert.DoesNotContain(line, pass.RebuffDue(t.Now, Margin));
            t.Tick(2);
            Assert.Contains(line, pass.RebuffDue(t.Now, Margin));
        }

        t.Run(t.Pass());
        Assert.Equal(ArmourLines.Concat(ArmourLines).Order(), t.ShieldLines.Order());
        Assert.Equal(Armed, t.Hands.Hands);
    }

    /// <summary>The server refuses one step: the pass ends by that step's name, no other is tried, and the hands are filled again as far as the server lets them be.</summary>
    [Theory]
    [InlineData("pack", "Round Shield", "swap:unwield-shield", Armed, 0)]
    [InlineData("pack", "Academy Dirk", "swap:unwield-weapon", Armed, 0)]
    [InlineData("wield", "Training Wand", "swap:wield-caster", Armed, 0)]
    [InlineData("mode", "8", "swap:magic-mode", Armed, 0)]
    [InlineData("pack", "Training Wand", "swap:unwield-caster", "Training Wand", 44)]
    [InlineData("wield", "Academy Dirk", "swap:wield-weapon", "", 44)]
    [InlineData("wield", "Round Shield", "swap:wield-shield", "Academy Dirk", 44)]
    public void A_step_the_server_refuses_ends_the_pass_by_name_and_a_start_puts_the_hands_right(string kind, string what, string failure, string hands, int casts)
    {
        var t = new SwordsmanPassRig();
        _ = kind switch
        {
            "pack" => t.Hands.RefusesPack.Add(what),
            "wield" => t.Hands.Refuses.Add(what),
            _ => t.Hands.RefusesMode.Add(CombatModes.Magic),
        };
        var pass = t.Pass();

        Assert.Equal(BuffStatus.Failed, t.Run(pass));

        output.WriteLine($"{pass.Result!.Failure} | {pass.Result.SwapFailure} | {pass.Result.SwapFields}: {string.Join(", ", t.Moves)}");
        Assert.StartsWith(failure, pass.Result.SwapFailure, StringComparison.Ordinal);
        Assert.Equal((hands, casts), (t.Hands.Hands, t.CastLines.Count));
        Assert.Contains(t.R.H.Log.Lines, l => l.Contains("FAILED " + failure, StringComparison.Ordinal));

        t.Hands.RefusesPack.Clear();
        t.Hands.Refuses.Clear();
        t.Hands.RefusesMode.Clear();
        Start(t);
        Assert.Equal(Armed, t.Hands.Hands);
    }

    [Fact]
    public void Without_two_free_slots_nothing_comes_off_and_the_reason_is_named()
    {
        var t = new SwordsmanPassRig();
        while (PackView.ReceiveRoom(t.State) > 1)
        {
            t.Hands.Give(HandItem.TrainingDirk);
        }

        var pass = t.Pass();
        Assert.Equal(BuffStatus.Failed, t.Run(pass));

        output.WriteLine(pass.Result!.SwapFailure);
        Assert.StartsWith("swap:no-room", pass.Result.SwapFailure, StringComparison.Ordinal);
        Assert.Empty(t.Moves);
        Assert.Empty(t.CastLines);
        Assert.Equal(Armed, t.Hands.Hands);
    }

    /// <summary>
    /// The pass is cut after each of the hands' eight moves. In the same session (the kill switch) what he wears is not remembered while the swap is open. A start then puts the weapon and the shield back: in that session, and in a new one
    /// that knows only what the server says he holds and wears.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_pass_cut_after_any_move_is_put_right_by_the_next_start(bool newSession)
    {
        for (var moves = 1; moves <= In.Length + Out.Length; moves++)
        {
            var t = new SwordsmanPassRig();
            var memory = new WornMemory();
            memory.Snapshot(t.State);
            var worn = memory.Set.Keys.ToHashSet();
            var pass = t.Pass();
            Assert.True(pass.Start(t.Now));
            Assert.True(t.While(now => pass.Step(now) == BuffStatus.Running && t.Moves.Count < moves));
            Assert.Equal(moves, t.Moves.Count);
            var cut = t.Hands.Hands;

            memory.Snapshot(t.State);
            Assert.True(worn.SetEquals(memory.Set.Keys), $"after {moves} moves ({cut}) the memory holds {memory.Set.Count} pieces");

            if (newSession)
            {
                t = Restarted(t);
                Assert.Equal(cut, t.Hands.Hands);
                memory = new WornMemory();
                memory.Snapshot(t.State);
            }

            Start(t);

            Assert.True(t.Hands.Hands == Armed, $"after {moves} moves ({cut}) a start leaves {t.Hands.Hands}");
            memory.Snapshot(t.State);
            Assert.Equal(2, memory.Set.Values.Count(at => (at & RoleHands.BothHands) != 0));
        }
    }

    /// <summary>He is attacked with the wand in his hand: the cast in flight ends, his weapon and shield come back at once, no pass begins while the attack is fresh, and a later one casts what is left and nothing twice.</summary>
    [Fact]
    public void Attacked_in_the_middle_he_takes_his_weapon_back_and_a_later_pass_casts_only_what_is_left()
    {
        var t = new SwordsmanPassRig();
        var pass = t.Pass();
        var (attacked, at) = (false, 0.0);
        t.Run(pass, each: () =>
        {
            if (!attacked && t.CastLines.Count == 5)
            {
                (attacked, at) = (true, t.Now);
                t.R.Server((p, s) => AceM3Writers.EvasionDefenderNotification(p, s, "Drudge Slinker"));
            }
        });

        var first = t.CastLines.Count;
        output.WriteLine($"attacked at {at:0.0}, hands back at {t.Now:0.0}: {pass.Result!.Fields}");
        Assert.InRange(first, 5, 6);
        Assert.InRange(t.Now - at, 0, 3);
        Assert.Equal((Armed, CombatModes.NonCombat), (t.Hands.Hands, t.State.Self.Qualities.CombatMode));
        Assert.Equal([.. In, .. Out], t.Moves);
        Assert.True(pass.Result.EndsWithWhatStands);

        t.Run(t.Pass());
        Assert.Equal((first, In.Length + Out.Length), (t.CastLines.Count, t.Moves.Count));

        t.Tick(RebuffDriver.FightQuietSeconds);
        t.Run(t.Pass());
        Assert.Equal(CharacterRole.Fighter.Buffs.Lines.Count(l => l.IsBuff) + ArmourLines.Count(), t.CastLines.Count);
        Assert.Equal(ArmourLines.Order(), t.ShieldLines.Order());
        Assert.All(t.CastLines.Except(ArmourLines), line => Assert.Single(t.CastLines, l => l == line));
        Assert.Equal(Armed, t.Hands.Hands);
    }

    /// <summary>With the bot's round on him he casts what it does not hold; without it, every line.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void With_the_bots_round_he_casts_what_the_round_does_not_hold(bool round)
    {
        var t = new SwordsmanPassRig();
        var sword = BuffBotWire.Sword;
        BuffBotCover.For(t.State).Set(round, "the test's", sword);
        if (round)
        {
            t.LandRound(sword);
        }

        var pass = t.Pass();
        t.Run(pass);

        output.WriteLine($"{pass.Result!.Cast} casts: {string.Join(", ", t.CastLines)}");
        var own = CharacterRole.Fighter.Buffs.Lines.Where(l => l.IsBuff).Select(l => l.Name).Where(n => !round || sword.Lines.All(b => b.Line != n)).ToList();
        Assert.Equal(own.Concat(ArmourLines).Order(), t.CastLines.Order());
        Assert.Equal(ArmourLines.Order(), t.ShieldLines.Order());
    }

    /// <summary>The same pass through each of its callers: the station at home and in the ground, the driver that keeps a player's lines up, and the death's rebuff.</summary>
    [Theory]
    [InlineData("station")]
    [InlineData("driver")]
    [InlineData("death")]
    public void Every_caller_of_the_pass_swaps_his_hands_the_same_way(string caller)
    {
        var t = new SwordsmanPassRig { Options = new BuffOptions { DriverUnattended = true } };
        var log = t.R.H.Log;
        var ended = false;
        switch (caller)
        {
            case "station":
                var station = new BuffScenario(GearKit.Bare, t.Caster.Table, t.Options, log, endSession: false, noGrant: true) { EndPass = BuffEndPass.Driver };
                ended = t.While(now => station.Step(t.View, now) == ScenarioStatus.Running);
                output.WriteLine($"{station.Stage} {station.Failure} {station.VerdictFields()}");
                Assert.Equal("done", station.Stage);
                Assert.Contains("swapped=yes swap_s=", station.VerdictFields(), StringComparison.Ordinal);
                break;
            case "driver":
                var driver = new RebuffDriver(t.Pass(), t.View.Actions, t.View, t.Options, log);
                ended = t.While(now =>
                {
                    driver.Tick(now);
                    return driver.LastResult is null;
                });
                output.WriteLine($"{driver.LastResult?.Fields} {driver.LastFailure}");
                break;
            default:
                using (var leg = new OwnPassLeg(t.Caster.Table, t.Options, log))
                {
                    ended = t.While(now => leg.Step(t.View, now) == ScenarioStatus.Running && leg.Stage != "place");
                    Assert.True(leg.BuffsAllUp, leg.Failure);
                }

                break;
        }

        Assert.True(ended);
        Assert.Equal([.. In, .. Out], t.Moves);
        Assert.Equal(ArmourLines.Order(), t.ShieldLines.Order());
        Assert.Equal((Armed, CombatModes.NonCombat), (t.Hands.Hands, t.State.Self.Qualities.CombatMode));
        Assert.Empty(t.Pass().RebuffDue(t.Now, 300));
    }

    /// <summary>He dies with the wand in his hand and half his lines cast: at the lifestone the weapon and the shield come back first, then the rebuff casts what the death took and not the armour lines, which stand on the items.</summary>
    [Fact]
    public void A_death_in_the_middle_of_the_pass_is_followed_by_a_pass_for_what_the_death_took()
    {
        var t = new SwordsmanPassRig();
        var pass = t.Pass();
        Assert.True(pass.Start(t.Now));
        var last = ArmourLines.Last();
        Assert.True(t.While(now => pass.Step(now) == BuffStatus.Running && !t.CastLines.Contains(last)));
        Assert.Equal("Training Wand", t.Hands.Hands);
        var before = t.CastLines.Count;
        var memory = new WornMemory();
        memory.Snapshot(t.State);
        Assert.Empty(memory.Set);

        t.R.Server((p, s) => AceM3Writers.MagicPurgeEnchantments(p, s));
        t.R.CombatModeIs(CombatModes.NonCombat);
        t.Tick();
        Assert.True(t.State.Self.Qualities.Enchantments.IsDefaultOrEmpty);
        Start(t);
        Assert.Equal(Armed, t.Hands.Hands);
        using var leg = new OwnPassLeg(t.Caster.Table, t.Options, t.R.H.Log);
        Assert.True(t.While(now => leg.Step(t.View, now) == ScenarioStatus.Running && leg.Stage != "place"));

        output.WriteLine($"{before} casts before, after: {string.Join(", ", t.CastLines.Skip(before))}");
        Assert.True(leg.BuffsAllUp, leg.Failure);
        Assert.Equal(CharacterRole.Fighter.Buffs.Lines.Where(l => l.IsBuff).Select(l => l.Name).Order(), t.CastLines.Skip(before).Order()); // his own lines once, and each armour line at the shield alone
        Assert.Equal(ArmourLines.Order(), t.ShieldLines.Order());
        Assert.Equal(Armed, t.Hands.Hands);
    }

    /// <summary>
    /// His whole pass at three levels, with the sheet he has bought and the spells he has learned by then (<see cref="SpendClimb"/>), the bot's round on him and his mana full. Each cast takes the server's own seconds for its spell
    /// (<see cref="HerTables.CastSeconds"/>). A heartbeat of 5 s gives him 1 mana times the Mana Renewal that stands, and 3 stamina times the round's Rejuvenation VII, half of that in a combat mode (Creature_Vitals.cs
    /// <c>VitalHeartBeat</c>, <c>GetStanceMod</c> @95ef426d). At 32 the pass ends at its limit (<c>buff_pass_wait_seconds</c>) with the shield's banes still to cast.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(5, null, "buffs=4/4", 2)]
    [InlineData(18, null, "buffs=5/5", 2)]
    [InlineData(32, null, "buffs=13/20", 1)]
    [InlineData(32, 0x4u, "buffs=8/8", 2)] // in a ground whose creatures bludgeon (DamageType), where the other banes are not kept up
    public void A_whole_pass_at_his_levels(int level, uint? field, string lines, int atTheShield)
    {
        const double ManaASecond = 1 / 5.0; // SELECT weenie_properties_float, weenie 1: type 5 over type 1
        const double StaminaASecond = 3 * 2.15 / 5.0; // type 4 over type 1, by stat_Mod_Val of spell 2186 (SELECT ace_world.spell)
        Dictionary<uint, double> renewal = new() { [212] = 1.1, [213] = 1.25, [214] = 1.4, [215] = 1.55 }; // SELECT ace_world.spell, Mana Renewal Self I to IV, stat_Mod_Val
        var sword = BuffBotWire.Sword;
        var climb = new SpendClimb(fixture.Dats, Policies.Swordsman(), sword, trips: true);
        climb.To(level);
        uint[] known = [.. CharacterRole.Fighter.Buffs.Lines.SelectMany(l => l.Spells).Select(s => s.Id).Where(climb.H.State.Self.Spellbook.Knows)];
        var t = new SwordsmanPassRig(climb.Qualities, SpellTableData.Load(fixture.Dats).Spells, known, armour: SpendClimb.Pieces(level) - 1, others: 3) { Options = new BuffOptions { WaitsForMana = true } };
        BuffBotCover.For(t.State).Set(true, "the test's", sword);
        t.LandRound(sword);
        var castSeconds = HerTables.FromDats(fixture.Dats, "hazzard").CastSeconds!;
        t.Caster.SecondsOf = castSeconds;
        t.Caster.CeilingCost = true; // the ceiling is ACE's price while Mana Conversion is untrained
        Assert.True(t.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxMana, out _, out var mana));
        Assert.True(t.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxStamina, out _, out var stamina));
        t.Caster.SetVitals(mana, stamina);
        var pass = t.Pass();
        pass.FieldDamageTypes = field;
        var began = t.Now;

        var status = t.Run(pass, each: () =>
        {
            t.Caster.ManaRegenPerSecond = ManaASecond * t.Caster.Landed.Select(id => renewal.GetValueOrDefault(id, 1.0)).DefaultIfEmpty(1.0).Max();
            t.Caster.StaminaRegenPerSecond = StaminaASecond * (t.State.Self.Qualities.CombatMode == CombatModes.NonCombat ? 1.0 : 0.5);
        });

        var seconds = t.Now - began;
        var casting = t.Caster.Answered.Sum(a => castSeconds(a.Spell)!.Value);
        var swap = double.Parse(pass.Result!.SwapFields!.Split("swap_s=")[1], CultureInfo.InvariantCulture);
        var modes = t.Moves.Count(m => m.StartsWith("mode:", StringComparison.Ordinal));
        output.WriteLine($"level {level}{(field is null ? string.Empty : " in the ground")}: maximum mana {mana}; {t.Caster.Answered.Count} casts, {t.Moves.Count - modes} moves of the hands, {modes} mode changes; {seconds:0} s: {casting:0} casting, {swap:0.0} swapping, {seconds - casting - swap:0} waiting for mana");
        output.WriteLine($"the lines last {t.Caster.Answered.Select(a => t.Caster.Table[a.Spell].Duration).Where(d => d > 0).Min():0} s; {pass.Result.Fields}");
        output.WriteLine($"it burns {string.Join(", ", MeanBurn(t).Select(b => $"{b.Value:0.0} {b.Key}"))} on average");
        Assert.Equal(BuffStatus.Done, status);
        Assert.StartsWith(lines + " ", pass.Result.Fields, StringComparison.Ordinal);
        Assert.Equal((atTheShield, 6), (t.ShieldLines.Count, t.Moves.Count - modes));
        Assert.Equal((Armed, CombatModes.NonCombat), (t.Hands.Hands, t.State.Self.Qualities.CombatMode));
        Assert.InRange(swap, 0, 1);
        Assert.InRange(seconds, 0, LadderLoader.For(CharacterRole.Fighter).Vitals.BuffPassWaitSeconds + 5);
    }

    [Fact]
    public void With_his_own_buffs_off_a_pass_ends_with_nothing_cast_and_nothing_moved_whoever_began_it()
    {
        var t = new SwordsmanPassRig();
        t.State.Policy = Policies.Swordsman(ownBuffs: false);

        Assert.Equal(BuffStatus.Done, t.Run(t.Pass()));

        Assert.Empty(t.Caster.Answered);
        Assert.Empty(t.Moves);
        Assert.Contains(t.R.H.Log.Entries, e => e.Message.StartsWith("buff: pass: aborted: no buff pass of its own: the settings file says own_buffs = off", StringComparison.Ordinal));
    }

    /// <summary>The memory of the worn set is asked at every frame of a pass, and after one that was cut: it holds his weapon and his shield throughout, and the restore gives both back with the caster out of the way first.</summary>
    [Fact]
    public void The_worn_sets_memory_keeps_his_weapon_and_shield_through_a_swap_and_the_restore_takes_them_back()
    {
        var t = new SwordsmanPassRig();
        var memory = new WornMemory();
        memory.Snapshot(t.State);
        var worn = memory.Entries();
        Assert.Contains(new WornEntry(t.Dirk, (uint)EquipMask.MeleeWeapon), worn);
        Assert.Contains(new WornEntry(t.Shield, (uint)EquipMask.Shield), worn);
        Assert.Equal(BuffStatus.Done, t.Run(t.Pass(), each: () =>
        {
            memory.Snapshot(t.State);
            Assert.Equal(worn, memory.Entries());
        }));

        var cut = new SwordsmanPassRig(held: false);
        var (dirk, shield) = (cut.Hands.Give(HandItem.AcademyDirk), cut.Hands.Give(HandItem.RoundShield));
        cut.Hands.Wear(HandItem.TrainingWand);
        cut.Hands.Ops.Clear();
        List<WornEntry> his = [new WornEntry(dirk, (uint)EquipMask.MeleeWeapon), new WornEntry(shield, (uint)EquipMask.Shield)];
        memory = new WornMemory();
        memory.Seed(his);
        memory.Snapshot(cut.State);
        Assert.Equal(his, memory.Entries());

        var restore = new WornRestorer(GroundCatalog.Get("holtburg-redoubt"), 5, cut.Caster.Table, cut.R.H.Log, "test", "the start-up audit", memory);
        Assert.True(cut.While(_ => restore.Step(cut.View), 120), "the restore did not end");
        Assert.Equal(["pack:Training Wand", "wield:Academy Dirk", "wield:Round Shield"], cut.Moves);
        Assert.Equal(Armed, cut.Hands.Hands);
        Assert.All(his, piece => Assert.Contains(piece, memory.Entries()));
    }

    /// <summary>
    /// His buffs over two lives of a line (3,600 s) as his fight asks for them: every 5 s a pass runs when one is due. The wand is in his hand for casts alone, and what the mana does not pay for is cast by a later pass. His stamina does not
    /// come back in the field here, for his swings take what does (docs/hazzard.md, "How a swing is chosen"). Printed: the passes, their seconds, the lines that stand and what the casts leave of his stamina.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(5, true, null)]
    [InlineData(5, false, null)]
    [InlineData(10, false, null)]
    [InlineData(18, true, null)]
    [InlineData(18, false, null)]
    [InlineData(32, true, null)]
    [InlineData(32, true, 0x4u)]
    [InlineData(32, false, 0x4u)]
    public void He_never_stands_with_the_wand_in_his_hand_and_no_line_he_cannot_cast_is_due(int level, bool round, uint? field)
    {
        const double ManaASecond = 1 / 5.0; // SELECT weenie_properties_float, weenie 1: type 5 over type 1
        var sword = BuffBotWire.Sword;
        var climb = new SpendClimb(fixture.Dats, Policies.Swordsman(), sword, trips: true);
        climb.To(level);
        uint[] known = [.. CharacterRole.Fighter.Buffs.Lines.SelectMany(l => l.Spells).Select(s => s.Id).Where(climb.H.State.Self.Spellbook.Knows)];
        var t = new SwordsmanPassRig(climb.Qualities, SpellTableData.Load(fixture.Dats).Spells, known, armour: SpendClimb.Pieces(level) - 1, others: 3);
        BuffBotCover.For(t.State).Set(round, "the test's", sword);
        if (round)
        {
            t.LandRound(sword, 7200);
        }

        t.Caster.SecondsOf = HerTables.FromDats(fixture.Dats, "hazzard").CastSeconds!;
        t.Caster.CeilingCost = true;
        Assert.True(t.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxMana, out _, out var mana));
        Assert.True(t.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxStamina, out _, out var stamina));
        t.Caster.SetVitals(mana, stamina);
        (t.Caster.ManaRegenPerSecond, t.Caster.StaminaRegenPerSecond) = (ManaASecond, 0);
        var (began, away, longest, passes, empty) = (t.Now, 0.0, 0.0, 0, 0);
        var stands = new List<string>();
        while (t.Now - began < 3600)
        {
            var read = t.Pass();
            read.FieldDamageTypes = field;
            var dueNow = read.RebuffDue(t.Now, 300);
            if (dueNow.Count == 0)
            {
                t.Tick(5);
                continue;
            }

            var (start, casts, said) = (t.Now, t.Caster.Answered.Count, t.R.H.Log.Lines.Count());
            Assert.Equal(BuffStatus.Done, t.Run(read));
            if (t.Caster.Answered.Count == casts && empty == 0)
            {
                output.WriteLine("EMPTY PASS due " + string.Join(", ", dueNow) + "\n" + string.Join("\n", t.R.H.Log.Lines.Skip(said).Take(30)));
            }

            Assert.Equal(Armed, t.Hands.Hands);
            passes++;
            empty += t.Caster.Answered.Count == casts ? 1 : 0;
            away += t.Now - start;
            longest = Math.Max(longest, t.Now - start);
            stands.Add($"{t.Now - began:0} s {read.Result!.Active}/{read.Result.Wanted}");
        }

        t.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxStamina, out var left, out _);
        output.WriteLine($"level {level}{(round ? string.Empty : ", no round")}{(field is null ? string.Empty : ", in the ground")}: maximum mana {mana}: {passes} passes in 3,600 s, {away:0} s in all, the longest {longest:0} s; {t.Caster.Answered.Count} casts; stamina {left} of {stamina} at the end; {string.Join(", ", stands.Take(14))}");
        Assert.Equal(0, empty);
        Assert.InRange(longest, 0, 60);
    }

    /// <summary>The server refuses the shield once on the way back: the next pass closes the swap, though nothing is due.</summary>
    [Fact]
    public void A_shield_refused_on_the_way_back_comes_back_with_the_next_pass()
    {
        var t = new SwordsmanPassRig();
        t.Hands.Refuses.Add("Round Shield");
        Assert.Equal(BuffStatus.Failed, t.Run(t.Pass()));
        Assert.True(HandsAside.Open(t.State));
        t.Hands.Refuses.Clear();
        var casts = t.Caster.Answered.Count;

        Assert.Equal(BuffStatus.Done, t.Run(t.Pass()));

        Assert.Equal((Armed, casts), (t.Hands.Hands, t.Caster.Answered.Count));
        Assert.False(HandsAside.Open(t.State));
    }

    /// <summary>The server refuses the wand: his lines are not due again until the named time is over, so his next fight is not stopped for the same refusal.</summary>
    [Fact]
    public void After_a_refused_swap_no_line_is_due_for_the_passs_limit()
    {
        var t = new SwordsmanPassRig();
        Assert.NotEmpty(t.Pass().RebuffDue(t.Now, 300));
        t.Hands.Refuses.Add("Training Wand");
        var pass = t.Pass();
        t.Run(pass);

        Assert.True(pass.Result!.EndsWithWhatStands);
        Assert.Empty(t.Pass().RebuffDue(t.Now, 300));
        t.Tick(LadderLoader.For(CharacterRole.Fighter).Vitals.BuffPassWaitSeconds + 1);
        Assert.NotEmpty(t.Pass().RebuffDue(t.Now, 300));
    }

    /// <summary>What a pass needs is read from the state: nothing is due without it, and every line is once it is there.</summary>
    [Theory]
    [InlineData("wand")]
    [InlineData("room")]
    [InlineData("mana")]
    [InlineData("off")]
    public void No_line_is_due_while_no_pass_could_cast_it(string lack)
    {
        var t = new SwordsmanPassRig(held: lack != "wand");
        if (lack == "wand")
        {
            t.Hands.Wear(HandItem.AcademyDirk);
            t.Hands.Wear(HandItem.RoundShield);
        }

        while (lack == "room" && PackView.ReceiveRoom(t.State) > 1)
        {
            t.Hands.Give(HandItem.TrainingDirk);
        }

        if (lack == "mana")
        {
            t.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxStamina, out _, out var stamina);
            t.Caster.SetVitals(1, stamina);
        }

        if (lack == "off")
        {
            t.State.Policy = Policies.Swordsman(ownBuffs: false);
        }

        t.R.Tick();
        Assert.Empty(t.Pass().RebuffDue(t.Now, 300));

        if (lack == "wand")
        {
            t.Hands.Give(HandItem.TrainingWand);
        }
        else if (lack == "mana")
        {
            Assert.True(t.While(now => t.Pass().RebuffDue(now, 300).Count == 0, 1200));
        }
        else if (lack == "off")
        {
            t.State.Policy = Policies.Swordsman();
        }
        else
        {
            return; // the packs stay full in this rig
        }

        Assert.NotEmpty(t.Pass().RebuffDue(t.Now, 300));
    }

    /// <summary>What the pass's casts burn on average with their schools' foci held, by component (<see cref="GearCasts.SlotBurnChance"/>).</summary>
    private static SortedDictionary<string, double> MeanBurn(SwordsmanPassRig t)
    {
        var burn = new SortedDictionary<string, double>(StringComparer.Ordinal);
        foreach (var info in t.Caster.Answered.Select(a => t.Caster.Table[a.Spell]))
        {
            Assert.True(GearCasts.TryCurrentSkill(t.State.Self.Qualities, GearCasts.SkillOf(info.School), out var skill, out _));
            foreach (var (component, slots) in AccountFormula.Counts(info, holdsFocus: true, "hazzard"))
            {
                Assert.True(ComponentWeenies.TryGetByComponent(component, out var weenie));
                burn[weenie.Name] = burn.GetValueOrDefault(weenie.Name) + (slots * GearCasts.SlotBurnChance(info, weenie.Cdm, skill));
            }
        }

        return burn;
    }

    private const string Armed = "Academy Dirk + Round Shield";

    /// <summary>The start check's hands step (<see cref="HandsRun"/>).</summary>
    private static void Start(SwordsmanPassRig t)
    {
        var run = new HandsRun();
        Assert.True(t.While(now => run.Step(t.View, now) == HandsStatus.Running, 60), "the start check's hands step did not end");
    }

    /// <summary>A new session with his things where the server has them.</summary>
    private static SwordsmanPassRig Restarted(SwordsmanPassRig cut)
    {
        var t = new SwordsmanPassRig(held: false);
        foreach (var item in new[] { HandItem.AcademyDirk, HandItem.RoundShield, HandItem.TrainingWand })
        {
            _ = cut.Hands.Hands.Contains(item.Name, StringComparison.Ordinal) ? t.Hands.Wear(item) : t.Hands.Give(item);
        }

        t.Hands.Ops.Clear();
        return t;
    }
}
