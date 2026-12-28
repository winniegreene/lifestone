using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Net.Messages;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>His own buff pass in the level up job (docs/hazzard.md, "His own buffs"): where it stands, what ends a fight for it, and what the panel says. The pass itself is <see cref="SwordsmanOwnBuffsTests"/>'.</summary>
public sealed partial class AutopilotSwordsmanTests
{
    [Fact]
    public void At_home_his_own_pass_follows_the_bots_round_and_then_he_goes_out()
    {
        var (w, hands) = Swordsman(Outskirts, atHome: true);
        DirkAndShieldInHand(hands);
        w.Factory.Script = spec => spec.Kind != StationKinds.BuffBot ? null : new ScriptedRun(
            spec.Name,
            _ =>
            {
                LandHisRound(w);
                return ScenarioStatus.Succeeded;
            },
            () => "word=sword");
        var autopilot = w.Autopilot(new AutopilotOptions { CharacterPolicy = Policies.Swordsman(), Job = AutopilotJob.LevelUp, SelfBuffCutover = SelfBuffCutover.Off, Minutes = 30, LadderQuests = false });
        var said = new List<PlainNow>();

        w.Run(autopilot, _ => w.Factory.Made.Any(m => m.Kind == StationKinds.DenFight), 6000, _ =>
        {
            hands.Pump();
            said.Add(HisWords.Of(autopilot.Plain));
        });

        Assert.Null(autopilot.StopName);
        string[] kinds = [.. w.Factory.Made.Select(m => m.Kind).Where(k => k is StationKinds.BuffBot or StationKinds.Buff or StationKinds.DenFight)];
        Assert.Equal([StationKinds.BuffBot, StationKinds.Buff, StationKinds.DenFight], kinds.Distinct());
        Assert.Contains(said, p => p.Doing == "Seeing to his buffs.");
        Assert.DoesNotContain(said, p => p.Doing.Contains("her buffs", StringComparison.Ordinal));
        Assert.DoesNotContain(w.Lines, l => l.StartsWith(AutopilotScenario.OwnPassPrefix, StringComparison.Ordinal));
    }

    /// <summary>
    /// Home after the bot's round with lines of his own due. An empty pool pays for none of them: he goes out at once with what he has, his weapon and shield stay in his hands, and the panel says why. The other row is the same evening
    /// with his mana full. A trip that ends at home asks the same (<see cref="JourneyFacts.PassAtHomeDue"/>).
    /// </summary>
    [Theory]
    [InlineData(0u, false)]
    [InlineData(60u, true)]
    public void At_home_after_the_bots_round_an_empty_pool_begins_no_pass(uint mana, bool pass)
    {
        var (w, hands) = Swordsman(Outskirts, atHome: true);
        var (prime, context) = (w.Prime!, (JourneyContext?)null);
        w.Prime = c => prime(context = c);
        w.Trip.Vendor.H.Describe(SwordsmanSheet.WithMana(SwordsmanSheet.Description(level: 5), 60, mana));
        DirkAndShieldInHand(hands);
        HasLinesToCast(w, hands);
        w.Factory.Script = spec => spec.Kind != StationKinds.BuffBot ? null : new ScriptedRun(
            spec.Name,
            _ =>
            {
                LandHisRound(w);
                return ScenarioStatus.Succeeded;
            },
            () => "word=sword");
        var autopilot = w.Autopilot(new AutopilotOptions { CharacterPolicy = Policies.Swordsman(), Job = AutopilotJob.LevelUp, SelfBuffCutover = SelfBuffCutover.Off, Minutes = 30, LadderQuests = false });
        var said = new List<PlainNow>();

        w.Run(autopilot, _ => w.Factory.Made.Any(m => m.Kind == StationKinds.DenFight), 6000, _ =>
        {
            hands.Pump();
            said.Add(HisWords.Of(autopilot.Plain));
        });

        Assert.Null(autopilot.StopName);
        var kinds = w.Factory.Made.Select(m => m.Kind).ToList();
        Assert.True(kinds.IndexOf(StationKinds.BuffBot) >= 0 && kinds.IndexOf(StationKinds.BuffBot) < kinds.IndexOf(StationKinds.DenFight), string.Join(",", kinds));
        Assert.Equal(pass, kinds.Contains(StationKinds.Buff));
        Assert.Equal(!pass, said.Any(p => p.Why == HisWords.Of(AutopilotPlain.BuffsUnpaidWhy)));
        Assert.Equal(!pass, w.Lines.Any(l => l.StartsWith(AutopilotScenario.OwnPassPrefix + "passed over: the mana does not pay for the lines that are due: ", StringComparison.Ordinal)));
        Assert.Equal(pass, context!.Facts.PassAtHomeDue!(w.Trip.View) is not null);
        Assert.Equal("Training Dirk + Round Shield", hands.Hands);
    }

    /// <summary>
    /// The bot's stop failed, so the lines of its round are his own pass's too. An empty pool pays for none: they are named as waiting for the mana, none is counted down, and no pass is made and none is tried again. The other row is the
    /// same visit with his mana full.
    /// </summary>
    [Theory]
    [InlineData(0u, false)]
    [InlineData(60u, true)]
    public void After_a_failed_stop_at_the_bot_an_empty_pool_begins_no_pass(uint mana, bool pass)
    {
        var (w, hands) = Swordsman(Outskirts, atHome: true);
        var (prime, context) = (w.Prime!, (JourneyContext?)null);
        w.Prime = c => prime(context = c);
        var sheet = SwordsmanSheet.WithMana(SwordsmanSheet.Description(level: 5), 60, mana);
        w.Trip.Vendor.H.Describe(sheet with { Skills = [.. sheet.Skills.Where(s => s.Id != MageTemplate.LifeMagic), new SkillDesc(MageTemplate.LifeMagic, 600, 1, SkillRules.TrainedClass, 0, 10, 0, 0)] });
        DirkAndShieldInHand(hands);
        HasLinesToCast(w, hands);
        var autopilot = w.Autopilot(new AutopilotOptions { CharacterPolicy = Policies.Swordsman(), Job = AutopilotJob.LevelUp, SelfBuffCutover = SelfBuffCutover.Off, Minutes = 30, LadderQuests = false });
        autopilot.Step(w.Trip.View, w.Now);
        var owner = context!.Facts.BotStopOwner!;

        owner.ReportAttempt(w.Trip.View, landed: false, retrying: false);
        var read = owner.ReadBotLines(w.Trip.View, BuffBotWire.Sword);
        var run = owner.OwnPass(w.Trip.View, BuffBotWire.Sword);

        output.WriteLine(read.Words());
        Assert.Equal((pass, true, pass), (read.Down.Count > 0, read.LeftAtLimit is { Count: > 0 }, run is not null));
        Assert.Equal(!pass, w.Lines.Any(l => l.StartsWith("buff bot: her own pass after the failed stop: none: the mana does not pay for the lines that are due (", StringComparison.Ordinal)));
    }

    /// <summary>
    /// No pass of his runs because his mana does not pay for the lines that are due. The log says so beside the bot's round and when a scroll he learned asks for a pass, and does not say that his lines stand.
    /// </summary>
    [Fact]
    public void The_log_names_the_mana_when_it_does_not_pay_beside_the_bot_and_after_a_scroll()
    {
        var (w, hands) = Swordsman(Outskirts, atHome: true);
        var (prime, context) = (w.Prime!, (JourneyContext?)null);
        w.Prime = c => prime(context = c);
        w.Trip.Vendor.H.Describe(SwordsmanSheet.WithMana(SwordsmanSheet.Description(level: 5), 60, 0));
        DirkAndShieldInHand(hands);
        HasLinesToCast(w, hands);
        var autopilot = w.Autopilot(new AutopilotOptions { CharacterPolicy = Policies.Swordsman(), Job = AutopilotJob.LevelUp, SelfBuffCutover = SelfBuffCutover.Off, Minutes = 30, LadderQuests = false });
        w.Run(autopilot, _ => w.Factory.Made.Any(m => m.Kind == StationKinds.DenFight), 6000, _ => hands.Pump());

        Assert.Null(context!.Facts.PassBesideBot!.Begin(w.Trip.View, BuffBotWire.Sword));
        Assert.Equal("pass beside the bot: act: none: the mana does not pay for the lines that are due, so she waits for the round", w.Lines.Last(l => l.StartsWith("pass beside the bot: act: ", StringComparison.Ordinal)));

        w.Trip.Vendor.State.Self.Spellbook.Learn(60001); // a spell of none of his lines
        var until = w.Now + 60;
        w.Run(autopilot, _ => w.Now >= until, 6000, _ => hands.Pump());

        output.WriteLine(string.Join("\n", w.Lines.Where(l => l.StartsWith("ladder: pass: ", StringComparison.Ordinal))));
        Assert.Contains(w.Lines, l => l.StartsWith("ladder: pass: settled: ", StringComparison.Ordinal) && l.Contains("would cast (the mana does not pay for the lines that are due): ", StringComparison.Ordinal));
        Assert.DoesNotContain(w.Lines, l => l.Contains("every wanted line stands", StringComparison.Ordinal));
    }

    /// <summary>
    /// No assessment finds him a ground. After each whole wait at home the bot is asked again while its round is due, and his own lines are cast again while any is due, so that the next assessment weighs him with them. A sheet that
    /// changes meanwhile starts the assessment anew and not the wait.
    /// </summary>
    [Theory]
    [InlineData(false, false, StationKinds.BuffBot)]
    [InlineData(false, true, StationKinds.BuffBot)]
    [InlineData(true, false, StationKinds.Buff)]
    public void While_no_ground_is_safe_the_stops_at_home_are_asked_again_after_each_wait(bool landed, bool sheetChanges, string kind)
    {
        var (w, hands) = AfterHisFirstJourney(mana: 400);
        w.Trip.Vendor.State.OwnerFigures = OwnerFigures.Of(AutopilotSettingsFile.Parse("[Settings]\ntries_before_moving_on = 1\n").Settings);
        HasLinesToCast(w, hands);
        var script = w.Factory.Script!;
        w.Factory.Script = spec => spec.Kind == StationKinds.BuffBot && !landed
            ? new ScriptedRun(spec.Name, _ => ScenarioStatus.Failed, () => "word=sword") { Failure = "buff-bot:no-answer" }
            : script(spec);
        var options = Climb;
        var asked = false;
        options.FirstPick.Arm(w.Trip.Context().Log, () => asked = true, () => asked = true);
        var begun = new List<(string Kind, double At)>();
        var changed = 0.0;

        w.Run(w.Autopilot(options), _ => begun.Count(b => b.Kind == kind) >= 3, 9000, _ =>
        {
            hands.Pump();
            begun.AddRange(Started(w).Skip(begun.Count).Select(k => (k, w.Now)));
            if (sheetChanges && w.Now - changed > 60)
            {
                changed = w.Now;
                options.FirstPick.Invalidate();
            }

            if (asked)
            {
                asked = false;
                options.FirstPick.Picked(GroundPickRule.Decide(RatingPlayMode.On, Redoubt, [], true, false) with { Level = 6, Pass = 1, HuntKinds = new Dictionary<string, IReadOnlySet<uint>>() });
            }
        });

        var at = begun.Where(b => b.Kind == kind).Select(b => b.At).ToList();
        Assert.Equal(3, at.Count);
        Assert.All(at.Zip(at.Skip(1)), pair => Assert.InRange(pair.Second - pair.First, FirstPickGate.BoundSeconds, FirstPickGate.BoundSeconds + 65));
        Assert.DoesNotContain(w.Factory.Made, m => m.Kind is StationKinds.DenFight or StationKinds.RungChange);
        Assert.Equal(landed ? 1 : 3, begun.Count(b => b.Kind == StationKinds.BuffBot));
        Assert.Contains(w.Lines, l => l.StartsWith("rating-pick: TODO(rating-no-ground): ", StringComparison.Ordinal) && l.Contains(" at level 6 ", StringComparison.Ordinal));
    }

    /// <summary>
    /// He stands in the ground with more lines due than <c>pass_home_over_lines</c> and a creature inside the quiet distance. A mage walks home for such a pass (<see cref="PassAtRestTests"/>). He never does: his lines wait until nothing
    /// can attack him.
    /// </summary>
    [Fact]
    public void A_creature_near_him_never_sends_him_home_for_his_lines()
    {
        var (w, hands) = Swordsman(Outskirts, atHome: false);
        w.Trip.Vendor.H.Describe(SwordsmanSheet.WithMana(SwordsmanSheet.Description(level: 5), 400));
        DirkAndShieldInHand(hands);
        HasLinesToCast(w, hands);
        var reads = BuffPasses.Reading(w.Trip.View, w.Spells!, new BuffOptions(), w.Trip.Vendor.H.Log);
        Assert.True(reads.PassCastsNow(w.Now, []) > LadderLoader.For(CharacterRole.Fighter).Vitals.PassHomeOverLines);
        PassAtRestTests.Creature(w, 22);
        var autopilot = w.Autopilot(new AutopilotOptions { CharacterPolicy = Policies.Swordsman(), Job = AutopilotJob.LevelUp, SelfBuffCutover = SelfBuffCutover.Off, Minutes = 30, LadderQuests = false });

        w.Run(autopilot, _ => w.Factory.Made.Any(m => m.Kind == StationKinds.DenFight), 6000, _ => hands.Pump());

        Assert.Null(autopilot.StopName);
        Assert.Contains(w.Factory.Made, m => m.Kind == StationKinds.Buff);
        Assert.DoesNotContain(w.Factory.Made, m => m.Kind == StationKinds.RungChange);
        Assert.DoesNotContain(w.Lines, l => l.Contains("ladder: pass: place: ", StringComparison.Ordinal));
    }

    [Fact]
    public void In_the_ground_with_no_buff_up_his_own_pass_runs_before_the_first_fight()
    {
        var (w, hands) = Swordsman(Den, atHome: false);
        DirkAndShieldInHand(hands);
        var autopilot = w.Autopilot(new AutopilotOptions());

        w.Run(autopilot, _ => w.Factory.Made.Any(m => m.Kind == StationKinds.DenFight), 6000, _ => hands.Pump());

        Assert.Null(autopilot.StopName);
        Assert.Equal([StationKinds.Buff, StationKinds.DenFight], w.Factory.Made.Select(m => m.Kind).Where(k => k is StationKinds.Buff or StationKinds.DenFight).Distinct());
    }

    /// <summary>The reads that begin his passes know what the creatures of his ground deal: a bane against anything else is not due, and the log says so.</summary>
    [Fact]
    public void A_bane_against_what_his_grounds_creatures_do_not_deal_is_not_due()
    {
        var (w, hands) = Swordsman("tusker-cave", atHome: true);
        hands.Wear(HandItem.TrainingDirk);
        hands.Wear(SwordsmanSheet.Shield);
        hands.Give(HandItem.TrainingWand);
        hands.Give(SwordsmanSheet.FociOfArtifice);
        HasLinesToCast(w, hands);
        var autopilot = w.Autopilot(new AutopilotOptions());

        w.Run(autopilot, _ => w.Factory.Made.Any(m => m.Kind == StationKinds.Buff), 6000, _ => hands.Pump());

        Assert.Contains(w.Lines, l => l == "buff: pass: Blade Bane on the shield: Blade Bane I takes nothing off a blow of the ground's damage types 0x4: not due");
        Assert.DoesNotContain(w.Lines, l => l.StartsWith("buff: pass: Bludgeon Bane on the shield: ", StringComparison.Ordinal));
    }

    /// <summary>
    /// A line is due in the field. His fight is never asked to cast it between kills, as a mage's is (<c>AutopilotF23Tests</c>): it goes on while something can attack him, the panel says why the buffs wait, and it stops for the pass
    /// once nothing can.
    /// </summary>
    [Fact]
    public void A_due_line_waits_for_quiet_and_then_his_fight_stops_for_the_pass()
    {
        var (w, hands) = LineDue();
        var fights = new List<AutopilotF23Tests.RefreshingFight>();
        w.Factory.WrapFight = f =>
        {
            fights.Add(new AutopilotF23Tests.RefreshingFight(f));
            return fights[^1];
        };
        var autopilot = w.Autopilot(new AutopilotOptions());
        var arrows = new List<AutopilotTransition>();
        autopilot.StateChanged = arrows.Add;
        w.Run(autopilot, a => a.State == AutopilotState.Fight, perFrame: _ => hands.Pump());
        HostileStands(w, 22);
        var said = new List<PlainNow>();
        var until = w.Now + 60;
        w.Run(autopilot, _ => w.Now >= until, perFrame: a =>
        {
            hands.Pump();
            said.Add(a.Plain);
        });

        Assert.Equal(AutopilotState.Fight, autopilot.State);
        Assert.DoesNotContain(arrows, a => a.To == AutopilotState.Upkeep);
        Assert.Contains(w.Lines, l => l.Contains("the upkeep is deferred while Tusker Guard 0x80000BD1 can attack within 24 m", StringComparison.Ordinal));
        Assert.Contains(said, p => p.Why == AutopilotPlain.BuffsWaitWhy);
        Assert.Equal((true, 0), (autopilot.RebuffWaits, autopilot.NextRebuffInSeconds)); // due, and the panel's next moves say what it waits for

        CreatureGone(w);
        w.Run(autopilot, a => a.State == AutopilotState.Upkeep, perFrame: _ => hands.Pump());
        Assert.Contains(arrows, a => a.To == AutopilotState.Upkeep && a.Why.StartsWith("buff-margin: ", StringComparison.Ordinal));
        Assert.All(fights, f => Assert.Empty(f.Asked));
        Assert.Equal("Seeing to his buffs.", HisWords.Of(autopilot.Plain).Doing);
        Assert.False(autopilot.RebuffWaits);
    }

    /// <summary>A spell learned in the field owes a pass. While a creature stands so near that his hands may not be emptied, the fight is not stopped for it: it would only start again.</summary>
    [Fact]
    public void A_learned_spell_stops_no_fight_while_his_pass_cannot_begin()
    {
        var (w, hands) = Swordsman(Outskirts, atHome: false);
        w.Trip.Vendor.H.Describe(SwordsmanSheet.WithMana(SwordsmanSheet.Description(level: 5), 400));
        DirkAndShieldInHand(hands);
        HasLinesToCast(w, hands);
        var autopilot = w.Autopilot(new AutopilotOptions { CharacterPolicy = Policies.Swordsman(), Job = AutopilotJob.LevelUp, SelfBuffCutover = SelfBuffCutover.Off, Minutes = 30, LadderQuests = false });
        w.Run(autopilot, a => a.State == AutopilotState.Fight, 6000, _ => hands.Pump());
        PassAtRestTests.Creature(w, 22);
        w.Trip.Vendor.State.Self.Spellbook.Learn(60001); // a spell of none of his lines
        var until = w.Now + 130; // the owed pass is asked again once a minute
        w.Run(autopilot, _ => w.Now >= until, 6000, _ => hands.Pump());

        Assert.DoesNotContain(w.Lines, l => l.Contains("stop asked (pass-owed)", StringComparison.Ordinal));
        Assert.Equal(AutopilotState.Fight, autopilot.State);
    }

    /// <summary>His book and the spell table hold his lines, his pack what a cast burns, his mana is full, and what stands on his gear is known: a pass has something to cast.</summary>
    private static void HasLinesToCast(ApWorld w, HandsServer hands)
    {
        var state = w.Trip.Vendor.State;
        hands.Give(SwordsmanSheet.PrismaticTapers);
        hands.Give(SwordsmanSheet.LeadScarabs);
        w.Spells = ScriptedCaster.BuildTable([.. CharacterRole.Fighter.Buffs.Lines]);
        foreach (var spell in CharacterRole.Fighter.Buffs.Lines.SelectMany(l => l.Spells))
        {
            state.Self.Spellbook.Learn(spell.Id);
        }

        ArmourBuffLedger.For(state).MarkSeeded();
    }

    /// <summary>The fight is asked to stop for the pass, and a creature comes while he empties the last corpse. The stop is taken back and he fights it; the pass comes at the next quiet.</summary>
    [Fact]
    public void A_creature_that_comes_before_the_fight_ends_takes_the_stop_back()
    {
        var (w, hands) = LineDue();
        LastCorpse? fight = null;
        w.Factory.WrapFight = f => fight = new LastCorpse(f, () => w.Now);
        var autopilot = w.Autopilot(new AutopilotOptions());
        w.Run(autopilot, _ => fight?.StopReason is not null, perFrame: _ => hands.Pump());
        Assert.Equal(AutopilotScenario.BuffMargin, fight!.StopReason);

        HostileStands(w, 20);
        var until = w.Now + 30;
        w.Run(autopilot, _ => w.Now >= until, perFrame: _ => hands.Pump());
        Assert.Equal(AutopilotState.Fight, autopilot.State);
        Assert.Null(fight.StopReason);
        Assert.Contains(w.Lines, l => l.Contains("the stop for the buff pass is taken back: Tusker Guard 0x80000BD1 can attack within 24 m", StringComparison.Ordinal));

        CreatureGone(w);
        w.Run(autopilot, a => a.State == AutopilotState.Upkeep, perFrame: _ => hands.Pump());
        Assert.Single(w.Factory.Fights);
    }

    /// <summary>The same where a spell he learned owes the pass: it could not begin with the creature there, so the stop would only leave him with a creature on him and no fight.</summary>
    [Fact]
    public void A_creature_that_comes_takes_back_the_stop_for_a_learned_spell_too()
    {
        var (w, hands) = Swordsman(Outskirts, atHome: false);
        w.Trip.Vendor.H.Describe(SwordsmanSheet.WithMana(SwordsmanSheet.Description(level: 5), 400));
        DirkAndShieldInHand(hands);
        HasLinesToCast(w, hands);
        LastCorpse? fight = null;
        w.Factory.WrapFight = f => fight = new LastCorpse(f, () => w.Now);
        var autopilot = w.Autopilot(new AutopilotOptions { CharacterPolicy = Policies.Swordsman(), Job = AutopilotJob.LevelUp, SelfBuffCutover = SelfBuffCutover.Off, Minutes = 30, LadderQuests = false });
        w.Run(autopilot, a => a.State == AutopilotState.Fight, 6000, _ => hands.Pump());
        w.Trip.Vendor.State.Self.Spellbook.Learn(60001); // a spell of none of his lines
        w.Run(autopilot, _ => fight?.StopReason is not null, 6000, _ => hands.Pump());
        Assert.Equal(AutopilotScenario.PassOwed, fight!.StopReason);

        PassAtRestTests.Creature(w, 22);
        var until = w.Now + 30;
        w.Run(autopilot, _ => w.Now >= until, 6000, _ => hands.Pump());
        Assert.Equal(AutopilotState.Fight, autopilot.State);
        Assert.Null(fight.StopReason);
        Assert.Contains(w.Lines, l => l.Contains("the stop for the buff pass is taken back: ", StringComparison.Ordinal));
    }

    /// <summary>The panel follows the hands through a pass, whichever station moves them.</summary>
    [Fact]
    public void The_panel_says_what_his_hands_do_for_his_buffs()
    {
        var (w, hands) = Swordsman(Den, atHome: false);
        DirkAndShieldInHand(hands);
        HasLinesToCast(w, hands);
        CasterSwap? swap = null;
        var aside = 0;
        w.Factory.Script = spec => spec.Kind != StationKinds.Buff ? null : new ScriptedRun(
            spec.Name,
            _ =>
            {
                if (swap is null)
                {
                    swap = CasterSwap.For(w.Trip.View.Actions, w.Trip.View.State, null, w.Trip.Vendor.H.Log)!;
                    swap.Begin(SwapDirection.In, w.Now);
                }

                if (swap.Step(w.Now) == SwapStatus.Running)
                {
                    return null;
                }

                Assert.Equal(SwapStatus.Done, swap.Status);
                if (swap.Direction == SwapDirection.Out)
                {
                    return ScenarioStatus.Succeeded;
                }

                if (++aside == 10)
                {
                    swap.Begin(SwapDirection.Out, w.Now);
                }

                return null;
            },
            () => "buffs=scripted");
        var autopilot = w.Autopilot(new AutopilotOptions());
        var said = new List<PlainNow>();

        w.Run(autopilot, _ => w.Factory.Made.Any(m => m.Kind == StationKinds.DenFight), 6000, a =>
        {
            hands.Pump();
            if (said.Count == 0 || said[^1] != HisWords.Of(a.Plain))
            {
                said.Add(HisWords.Of(a.Plain));
            }
        });

        const string Both = "the Training Dirk and the Round Shield";
        string[] doing = [.. said.Select(p => p.Doing)];
        output.WriteLine(string.Join(" | ", doing));
        var first = Array.IndexOf(doing, "Putting away " + Both + ".");
        Assert.True(first > 0);
        Assert.Equal(["Seeing to his buffs.", "Putting away " + Both + ".", "Casting his buffs.", "Taking back " + Both + "."], doing[(first - 1)..(first + 3)]);
        Assert.Equal("Training Dirk + Round Shield", hands.Hands);
    }

    /// <summary>He stands in the ground, knows every line of his own, and none is on him.</summary>
    private (ApWorld World, HandsServer Hands) LineDue()
    {
        var (w, hands) = Swordsman(Den, atHome: false);
        DirkAndShieldInHand(hands);
        HasLinesToCast(w, hands);
        return (w, hands);
    }

    /// <summary>A creature that can attack him.</summary>
    private static void HostileStands(ApWorld w, float metres)
    {
        var at = w.Trip.View.State.Self.Position!.Value;
        var r = w.Trip.Vendor.H.R;
        var basis = ReducerHarness.Create(StandingCreature, ReducerHarness.Stamps(), ReducerHarness.Position(at.CellId, at.Frame.Origin.X + metres, at.Frame.Origin.Y, at.Frame.Origin.Z), name: "Tusker Guard");
        r.Reducer.OnCreateObject(r.Context, basis with { Weenie = basis.Weenie with { ItemType = 0x10, ObjectDescriptionFlags = WorldObjectTable.AttackableFlag, WeenieClassId = w.Ground.TargetWcids()[0] } }, isUpdate: false);
    }

    /// <summary>A scripted fight whose safe point comes four seconds after the stop is asked.</summary>
    private sealed class LastCorpse(ScriptedFight inner, Func<double> now) : IStationRun, IStoppableFight
    {
        private double _askedAt;

        public string Name => inner.Name;

        public string Stage => inner.Stage;

        public string? Failure => inner.Failure;

        public double? WhereMaxMetres => null;

        public long Unmatched => 0;

        public bool Ok => inner.Ok;

        public int Kills => inner.Kills;

        public FightStopReason? StopReason { get; private set; }

        public void RequestStop(FightStopReason reason)
        {
            if (StopReason is null)
            {
                (StopReason, _askedAt) = (reason, now());
            }
        }

        public bool WithdrawStop(FightStopReason reason)
        {
            var asked = StopReason == reason;
            StopReason = asked ? null : StopReason;
            return asked;
        }

        public ScenarioStatus Step(IGameSessionView session, double at)
        {
            if (StopReason is { } reason && now() - _askedAt >= 4)
            {
                inner.RequestStop(reason);
            }

            return inner.Step(session, at);
        }

        public string VerdictFields() => inner.VerdictFields();
    }
}
