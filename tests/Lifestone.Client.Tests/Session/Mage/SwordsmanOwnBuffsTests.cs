using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;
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
        Assert.False(pass.Result.CastsItsAttack);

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

    /// <summary>
    /// He dies with the wand in his hand and part of his lines cast: at the lifestone the weapon and the shield come back first, then the rebuff casts what the death took and the rest, and no armour line twice, for those stand on the items.
    /// </summary>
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
        Assert.Equal(CharacterRole.Fighter.Buffs.Lines.Where(l => l.IsBuff).Select(l => l.Name).Except(ArmourLines).Order(), t.CastLines.Skip(before).Except(ArmourLines).Order());
        Assert.Equal(ArmourLines.Concat(ArmourLines).Order(), t.CastLines.Where(ArmourLines.Contains).Order()); // over the two passes, once on what he wears and once at the shield
        Assert.Equal(ArmourLines.Order(), t.ShieldLines.Order());
        Assert.Equal(Armed, t.Hands.Hands);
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
    /// His buffs over two lives of a line (3,600 s) as his fight in <paramref name="ground"/> asks for them: every 5 s a pass runs when one is due. The wand is in his hand for casts alone, and what the mana does not pay for is cast by a
    /// later pass. No stamina comes back here, so what he has at the end is what the passes left him. Printed: the passes, their casts and seconds, and the share of the hour each line stood (docs/hazzard.md, "His own buffs").
    /// With <paramref name="armourAlone"/> he knows the armour lines alone, none that changes no blow.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(5, true, "holtburg-redoubt", false)]
    [InlineData(5, false, "holtburg-redoubt", false)]
    [InlineData(18, true, "tusker-cave", false)]
    [InlineData(18, false, "tusker-cave", false)]
    [InlineData(32, true, "tusker-abode", false)]
    [InlineData(32, true, "tusker-abode", true)]
    [InlineData(32, false, "tusker-abode", false)]
    public void He_never_stands_with_the_wand_in_his_hand_and_no_line_he_cannot_cast_is_due(int level, bool round, string ground, bool armourAlone)
    {
        const double Hour = 3600, Look = 5;
        var sword = BuffBotWire.Sword;
        var climb = new SpendClimb(fixture.Dats, Policies.Swordsman(), sword, trips: true);
        climb.To(level);
        var learned = CharacterRole.Fighter.Buffs.Lines.Where(l => !armourAlone || l.Role == ProfileRole.ItemBuffArmor);
        uint[] known = [.. learned.SelectMany(l => l.Spells).Select(s => s.Id).Where(climb.H.State.Self.Spellbook.Knows)];
        var t = new SwordsmanPassRig(climb.Qualities, SpellTableData.Load(fixture.Dats).Spells, known, others: 3);
        BuffBotCover.For(t.State).Set(round, "the test's", sword);
        if (round)
        {
            t.LandRound(sword, 2 * Hour);
        }

        t.LandWornSpells();
        t.Caster.SecondsOf = HerTables.FromDats(fixture.Dats, "hazzard").CastSeconds!;
        t.Caster.CeilingCost = true;
        Assert.True(t.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxMana, out _, out var mana));
        Assert.True(t.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxStamina, out _, out var stamina));
        t.Caster.SetVitals(mana, stamina);
        t.Caster.StaminaRegenPerSecond = 0;
        t.Examine();
        var deals = ArmourBanes.FieldMask(GroundCatalog.Get(ground));
        var ledger = ArmourBuffLedger.For(t.State);
        var (began, away, longest, passes, empty) = (t.Now, 0.0, 0.0, 0, 0);
        var stood = new Dictionary<string, double>(StringComparer.Ordinal);
        var (bare, kept) = (0.0, 0.0); // what a blow keeps before his first pass, and over the hour
        var lines = new List<BuffCycle.LineState>();
        var last = t.Now;
        while (t.Now - began < Hour)
        {
            t.Caster.ManaRegenPerSecond = SwordsmanPassRig.ManaBack * VitalsPolicy.RegenMultipliers(t.State.Self.Qualities).Mana;
            var read = t.Pass();
            (read.FieldDamageTypes, read.GroundDamageTypes) = (deals, deals);
            bare = bare == 0 ? read.BlowKept(t.Now) : bare;
            if (read.RebuffDue(t.Now, 300).Count == 0)
            {
                t.Tick(Look);
            }
            else
            {
                var (start, casts) = (t.Now, t.Caster.Answered.Count);
                Assert.Equal(BuffStatus.Done, t.Run(read));
                Assert.Equal(Armed, t.Hands.Hands);
                passes++;
                empty += t.Caster.Answered.Count == casts ? 1 : 0;
                away += t.Now - start;
                longest = Math.Max(longest, t.Now - start);
            }

            kept += read.BlowKept(t.Now) * (t.Now - last);
            read.ReadLines(t.Now, lines);
            foreach (var line in lines)
            {
                stood[line.Line.Name] = stood.GetValueOrDefault(line.Line.Name) + (line.Active ? t.Now - last : 0);
                if (line.Line.Role == ProfileRole.ItemBuffArmor)
                {
                    var at = line.Line.Name + " at the shield";
                    stood[at] = stood.GetValueOrDefault(at) + (ledger.TryGet(t.Shield, line.Line.Name, out var entry) && entry.ExpiresAt > t.Now ? t.Now - last : 0);
                }
            }

            last = t.Now;
        }

        t.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxStamina, out var left, out _);
        output.WriteLine($"level {level}{(round ? string.Empty : ", no round")}{(armourAlone ? ", the armour lines alone" : string.Empty)}, {ground} (damage types 0x{deals:X}): maximum mana {mana}: {passes} passes, {t.Caster.Answered.Count} casts, {away:0} s in all, the longest {longest:0} s; stamina {left} of {stamina} at the end; a blow keeps {100 * bare:0.0} % of its damage before the first pass and {100 * kept / (t.Now - began):0.0} % over the hour");
        output.WriteLine("  stood: " + string.Join(", ", stood.Where(l => l.Value > 0).OrderByDescending(l => l.Value).Select(l => $"{l.Key} {100 * l.Value / (t.Now - began):0} %")));
        output.WriteLine("  never: " + string.Join(", ", stood.Where(l => l.Value == 0).Select(l => l.Key)));
        output.WriteLine("  cast at the shield: " + string.Join(", ", t.Caster.OnItems.GroupBy(c => c.Spell).Select(g => $"{g.Count()} x {t.Caster.Table[g.Key].Name}")));
        output.WriteLine("  cast on himself: " + string.Join(", ", t.Caster.Answered.GroupBy(c => c.Spell).Select(g => (Times: g.Count() - t.Caster.OnItems.Count(c => c.Spell == g.Key), g.Key)).Where(c => c.Times > 0).Select(c => $"{c.Times} x {t.Caster.Table[c.Key].Name}")));
        foreach (var why in t.R.H.Log.Lines.Where(l => l.EndsWith(": not due", StringComparison.Ordinal)).Distinct())
        {
            output.WriteLine("  " + why);
        }

        Assert.Equal((0, stamina), (empty, left));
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
            t.Caster.ManaRegenPerSecond = SwordsmanPassRig.ManaBack;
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
            t.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxMana, out _, out var max);
            Assert.True(t.While(now => t.Pass().RebuffDue(now, 300).Count == 0, max / SwordsmanPassRig.ManaBack));
            Assert.True(t.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxMana, out var mana, out _) && mana == max, "his lines are due with " + mana + " of " + max + " mana");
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
